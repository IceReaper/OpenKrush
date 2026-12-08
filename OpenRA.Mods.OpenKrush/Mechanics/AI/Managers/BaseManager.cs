#region Copyright & License Information

/*
 * Copyright 2007-2026 The OpenKrush Developers (see AUTHORS)
 * This file is part of OpenKrush, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */

#endregion

namespace OpenRA.Mods.OpenKrush.Mechanics.AI.Managers;

using Common.Traits;
using Construction.Traits;
using Oil.Traits;
using OpenRA.Traits;
using Terrain.Traits;
using Role = BotRoles.Role;

// Constructs what the BasePlanner wants, one building at a time per queue, and replaces a lost base center.
public class BaseManager : IBotManager
{
	private readonly BasePlanner planner = new();

	private int? baseCenterLost;

	public void Tick(BotContext context)
	{
		this.Construct(context);
	}

	private void Construct(BotContext context)
	{
		this.planner.Forget(context);

		var bases = context.Bases().ToArray();

		if (bases.Length == 0)
		{
			this.RebuildBaseCenter(context);

			return;
		}

		this.baseCenterLost = null;

		foreach (var queue in context.Player.PlayerActor.TraitsImplementing<SelfConstructingProductionQueue>())
		{
			// Buildings under construction at the same time slow each other down: one at a time, but always one.
			// Money to spare goes into more factories instead, as units built in different factories do not.
			if (!queue.Enabled || queue.Constructing > 0)
				continue;

			var buildables = queue.BuildableItems().ToArray();

			if (buildables.Length == 0)
				continue;

			var main = bases.MinBy(actor => actor.ActorID);

			foreach (var baseCenter in bases)
			{
				var fitting = buildables.Where(info => !this.planner.NoSpace(context, baseCenter, info)).ToArray();
				var plan = this.planner.Plan(context, baseCenter, main, fitting);

				if (plan == null)
					continue;

				// Construction is paid while building, so half of the price is enough to start. Until then the
				// money is saved, the next base only gets a turn once this one is satisfied.
				var cost = context.Cost(plan.Value.Building) / 2;

				if (context.Spendable < cost)
				{
					context.Savings += cost;

					break;
				}

				if (this.Place(context, queue, plan.Value.Building, plan.Value.Anchor, baseCenter) is not { } placed)
				{
					this.planner.DidNotFit(context, baseCenter, plan.Value.Building, baseCenter != main && context.Roles.Is(plan.Value.Building, Role.UnitProducer));

					continue;
				}

				// The power station belongs to the drillrig it was planned for, wherever it ended up.
				if (context.Roles.Is(plan.Value.Building, Role.PowerStation)
					&& context.OwnWith(Role.Drillrig).FirstOrDefault(drillrig => drillrig.Location == plan.Value.Anchor) is { } forDrillrig)
					context.OilSites.Placed(forDrillrig, placed, context.World.WorldTick);

				break;
			}
		}
	}

	// Any building can construct a base center. Without one, nothing else gets built: a new one goes where the most
	// buildings remain, as that is where the base was.
	private void RebuildBaseCenter(BotContext context)
	{
		var buildings = context.OwnWith(Role.Building).ToArray();

		if (buildings.Length == 0)
		{
			this.baseCenterLost = null;

			return;
		}

		this.baseCenterLost ??= context.World.WorldTick;

		if (context.World.WorldTick - this.baseCenterLost < context.Info.BaseCenterRebuildDelay)
			return;

		var radius = context.Info.DefenseRadius * context.Info.DefenseRadius;

		var sites = buildings.OrderByDescending(building => buildings.Count(other => (other.Location - building.Location).LengthSquared <= radius))
			.ToArray();

		foreach (var queue in context.Player.PlayerActor.TraitsImplementing<SelfConstructingProductionQueue>())
		{
			if (!queue.Enabled || queue.Constructing > 0)
				continue;

			var baseCenter = queue.BuildableItems().Where(info => context.Roles.Is(info, Role.BaseCenter)).MinByOrDefault(context.Cost);

			if (baseCenter == null)
				continue;

			var cost = context.Cost(baseCenter) / 2;

			if (context.Spendable < cost)
			{
				context.Savings += cost;

				return;
			}

			foreach (var site in sites)
			{
				if (this.Place(context, queue, baseCenter, site.Location, site) != null)
					return;
			}
		}
	}

	// Returns the cell the building is placed at.
	private CPos? Place(BotContext context, ProductionQueue queue, ActorInfo building, CPos anchor, Actor baseCenter)
	{
		var buildingInfo = building.TraitInfoOrDefault<BuildingInfo>();

		if (buildingInfo == null)
			return null;

		var patches = context.Intel.KnownOilPatches.Select(patch => patch.Location).ToArray();

		// Power stations belong right next to the oil, so tankers drive short distances. Everything else keeps
		// that space free. Cells are footprint origins, the reserve is measured from the footprint center.
		var reserve = context.Roles.Is(building, Role.PowerStation) ? 9 : context.Info.OilReserveRadius * context.Info.OilReserveRadius;
		var center = new CVec(buildingInfo.Dimensions.X / 2, buildingInfo.Dimensions.Y / 2);

		// Walls are planned cell by cell and connect to the wall on the same line.
		var line = building.HasTraitInfo<LineBuildInfo>();

		if (line)
		{
			context.Bot.QueueOrder(
				new("LineBuild", context.Player.PlayerActor, Target.FromCell(context.World, anchor), false)
				{
					TargetString = building.Name, ExtraData = queue.Actor.ActorID, SuppressVisualFeedback = true
				}
			);

			return anchor;
		}

		// Free cells between buildings keep the ways open for units and tankers. Power stations stand right at
		// their drillrig, walls are meant to close gaps.
		var spacing = context.Info.BuildingSpacing;

		bool Spaced(CPos cell)
		{
			for (var y = -spacing; y < buildingInfo.Dimensions.Y + spacing; y++)
			{
				for (var x = -spacing; x < buildingInfo.Dimensions.X + spacing; x++)
				{
					foreach (var actor in context.World.ActorMap.GetActorsAt(cell + new CVec(x, y)))
					{
						if (actor.Info.HasTraitInfo<BuildingInfo>()
							&& !actor.Info.HasTraitInfo<LineBuildNodeInfo>()
							&& !actor.Info.HasTraitInfo<OilPatchInfo>()
							&& !context.Roles.Is(actor.Info, Role.Drillrig))
							return false;
					}
				}
			}

			return true;
		}

		// Towers on top of a cliff reach everything below, and nothing below reaches them: worth a detour of a
		// few cells.
		var terrain = context.Roles.Is(building, Role.Defense) ? context.World.WorldActor.TraitOrDefault<TerrainAttributes>() : null;

		// A full base grows: what does not fit close to the base center may stand further out.
		IEnumerable<CPos> Cells(int radius)
		{
			return context.World.Map.FindTilesInAnnulus(anchor, 0, radius)
				.Where(cell => (cell - baseCenter.Location).LengthSquared <= radius * radius)
				.Where(cell => patches.All(patch => (patch - (cell + center)).LengthSquared > reserve))
				.OrderBy(cell => (cell - anchor).LengthSquared - (terrain != null && terrain.IsAboveCliff(cell + center, 2) ? 16 : 0));
		}

		foreach (var cell in Cells(context.Info.DefenseRadius).Concat(Cells(BasePlanner.GrownRadius(context))))
		{
			if (!context.World.CanPlaceBuilding(cell, building, buildingInfo, null) || !Spaced(cell))
				continue;

			if (!buildingInfo.IsCloseEnoughToBase(context.World, context.Player, building, cell))
				continue;

			context.Bot.QueueOrder(
				new("PlaceBuilding", context.Player.PlayerActor, Target.FromCell(context.World, cell), false)
				{
					TargetString = building.Name, ExtraData = queue.Actor.ActorID, SuppressVisualFeedback = true
				}
			);

			return cell;
		}

		return null;
	}
}
