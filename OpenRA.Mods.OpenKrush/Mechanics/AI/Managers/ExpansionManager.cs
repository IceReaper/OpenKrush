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
using OpenRA.Traits;
using Role = BotRoles.Role;

// Sends mobile bases to new oil fields, as many at once as the money allows, and deploys them there. Without a free
// field left, it points the army at the least guarded one, see BotContext.ContestedExpansion.
public class ExpansionManager : IBotManager
{
	private readonly Dictionary<Actor, CPos> expansions = new();

	private int lastExpansion;

	public void Tick(BotContext context)
	{
		var expansion = context.Bases().Any() ? this.FindExpansion(context, context.BaseCenter ?? context.Player.HomeLocation) : null;
		context.ExpansionAvailable = expansion != null;
		context.ContestedExpansion = context.Bases().Any() && expansion == null ? this.ContestedField(context) : null;

		this.ProduceMobileBases(context);
		this.HandleMobileBases(context);
	}

	// Bases keep getting added during the whole game: more oil fields mean more income and more fronts. The bot
	// expands whenever it can, next to defending and attacking: a free oil field without enemies around, no base
	// under attack, and the money for it. Plenty of money sends several mobile bases at once, each to its own field.
	private void ProduceMobileBases(BotContext context)
	{
		var bases = context.Bases().ToArray();
		var hungry = context.FreeOilPatches == 0 && context.WorkingDrillrigs < context.Info.DrillrigsPerBase * Math.Max(1, bases.Length);

		if (context.World.WorldTick < this.lastExpansion + context.Info.ExpansionDelay)
			return;

		var underway = context.OwnWith(Role.MobileBase).Count() + context.Production.Queued(info => context.Roles.Is(info, Role.MobileBase));
		var parallel = Math.Clamp(context.Spendable / Math.Max(1, context.Info.SurplusCash), 1, context.Info.MaximumParallelExpansions);

		if (underway >= parallel)
			return;

		if (bases.Any(actor => context.Intel.HasEnemyNear(actor.CenterPosition, context.Info.DefenseRadius)))
			return;

		if (this.FindExpansion(context, context.BaseCenter ?? context.Player.HomeLocation) == null)
			return;

		// Mobile bases already heading somewhere hold their field; each further one needs a field of its own.
		var withoutField = underway - this.expansions.Keys.Count(actor => !actor.IsDead && actor.IsInWorld);

		if (withoutField > 0 && this.FreeFields(context) <= withoutField)
			return;

		if (context.Production.TryProduce(info => context.Roles.Is(info, Role.MobileBase), hungry ? 0 : context.Info.CashReserve))
			this.lastExpansion = context.World.WorldTick;
	}

	private void HandleMobileBases(BotContext context)
	{
		foreach (var expansion in this.expansions.Keys.Where(actor => actor.IsDead || !actor.IsInWorld).ToArray())
			this.expansions.Remove(expansion);

		var hasBase = context.Bases().Any();

		foreach (var mobileBase in context.OwnWith(Role.MobileBase).Where(actor => actor.IsIdle))
		{
			if (!hasBase)
			{
				// The first base goes where the game started us, or as close to it as the building fits.
				this.Deploy(context, mobileBase, mobileBase.Location);

				continue;
			}

			if (!this.expansions.TryGetValue(mobileBase, out var target))
			{
				var oil = this.FindExpansion(context, mobileBase.Location);
				var site = oil == null ? null : ExpansionManager.DeploySpot(context, mobileBase, oil.Value);

				if (site == null)
					continue;

				target = site.Value;
				this.expansions[mobileBase] = target;
			}

			if (mobileBase.Location != target)
			{
				context.Move(mobileBase, context.World.Map.CenterOfCell(target));

				continue;
			}

			if (mobileBase.Trait<Transforms>().CanDeploy())
			{
				context.Order("DeployTransform", mobileBase, Target.FromActor(mobileBase));

				continue;
			}

			// Something took the spot meanwhile: look for the next one around it.
			var spot = ExpansionManager.DeploySpot(context, mobileBase, target);

			if (spot == null)
				this.expansions.Remove(mobileBase);
			else
				this.expansions[mobileBase] = spot.Value;
		}
	}

	private void Deploy(BotContext context, Actor mobileBase, CPos near)
	{
		if (mobileBase.Trait<Transforms>().CanDeploy())
		{
			context.Order("DeployTransform", mobileBase, Target.FromActor(mobileBase));

			return;
		}

		var spot = ExpansionManager.DeploySpot(context, mobileBase, near);

		if (spot != null)
			context.Move(mobileBase, context.World.Map.CenterOfCell(spot.Value));
	}

	// The closest cell to deploy at which keeps the space around oil free for power stations.
	private static CPos? DeploySpot(BotContext context, Actor mobileBase, CPos near)
	{
		var transforms = mobileBase.Trait<Transforms>();
		var into = context.World.Map.Rules.Actors[transforms.Info.IntoActor];
		var buildingInfo = into.TraitInfo<BuildingInfo>();
		var patches = context.Intel.KnownOilPatches.Select(patch => patch.Location).ToArray();
		var reserve = context.Info.OilReserveRadius * context.Info.OilReserveRadius;

		return context.World.Map.FindTilesInAnnulus(near, 0, context.Info.OilReserveRadius + 8)
			.Where(candidate => patches.All(patch => (patch - candidate).LengthSquared > reserve))
			.Where(candidate => context.World.CanPlaceBuilding(candidate + transforms.Info.Offset, into, buildingInfo, mobileBase))
			.Select(candidate => (CPos?)candidate)
			.MinByOrDefault(candidate => (candidate!.Value - near).LengthSquared);
	}

	// Oil patches away from the existing bases and expansions, not known to be occupied by an enemy.
	private CPos[] FreePatches(BotContext context)
	{
		return context.Intel.KnownOilPatches.Select(patch => patch.Location).Where(cell => this.IsFree(context, cell)).ToArray();
	}

	private bool IsFree(BotContext context, CPos cell)
	{
		var fieldRange = context.Info.OilClaimRange * context.Info.OilClaimRange / 4;

		return context.Bases().All(actor => (actor.Location - cell).LengthSquared > fieldRange)
			&& !this.expansions.Values.Any(target => (target - cell).LengthSquared <= fieldRange)
			&& !context.Intel.HasEnemyNear(context.World.Map.CenterOfCell(cell), context.Info.DefenseRadius)
			&& context.Intel.HostileStrengthNear(context.World.Map.CenterOfCell(cell), WDist.FromCells(context.Info.DefenseRadius)) == 0
			&& !context.Intel.IsBuiltOn(context.World.Map.CenterOfCell(cell), context.Info.DefenseRadius)
			&& !context.Intel.RememberedEnemyBuildings.Any(frozen => (context.World.Map.CellContaining(frozen.CenterPosition) - cell).LengthSquared <= fieldRange);
	}

	// Free patches close together form one field, one base each.
	private int FreeFields(BotContext context)
	{
		var fieldRange = context.Info.OilClaimRange * context.Info.OilClaimRange / 4;
		var patches = this.FreePatches(context).ToList();
		var fields = 0;

		while (patches.Count > 0)
		{
			var first = patches[0];
			patches.RemoveAll(patch => (patch - first).LengthSquared <= fieldRange);
			fields++;
		}

		return fields;
	}

	// Known oil no base of the bot claims, kept free only by enemy units and towers, not by an enemy base: the one
	// with the least strength around it, the closest of those.
	private (WPos Position, int Strength)? ContestedField(BotContext context)
	{
		var fieldRange = context.Info.OilClaimRange * context.Info.OilClaimRange / 4;
		var radius = WDist.FromCells(context.Info.DefenseRadius);
		var home = context.BaseCenter ?? context.Player.HomeLocation;

		return context.Intel.KnownOilPatches.Select(patch => patch.Location)
			.Where(cell => context.Bases().All(actor => (actor.Location - cell).LengthSquared > fieldRange))
			.Where(cell => !this.expansions.Values.Any(target => (target - cell).LengthSquared <= fieldRange))
			.Where(
				cell => !context.Intel.RememberedEnemyBuildings.Any(
					frozen => !context.Roles.Is(frozen.Info, Role.Defense) && (context.World.Map.CellContaining(frozen.CenterPosition) - cell).LengthSquared <= fieldRange
				)
			)
			.Select(cell => (Cell: cell, Position: context.World.Map.CenterOfCell(cell)))
			.Select(field => (field.Cell, field.Position, Strength: context.Intel.EnemyStrengthAt(field.Position) + context.Intel.HostileStrengthNear(field.Position, radius)))
			.Where(field => field.Strength > 0)
			.OrderBy(field => field.Strength)
			.ThenBy(field => (field.Cell - home).LengthSquared)
			.Select(field => ((WPos, int)?)(field.Position, field.Strength))
			.FirstOrDefault();
	}

	// The richest free oil field.
	private CPos? FindExpansion(BotContext context, CPos from)
	{
		var fieldRange = context.Info.OilClaimRange * context.Info.OilClaimRange / 4;
		var patches = this.FreePatches(context);

		if (patches.Length > 0)
			return patches.OrderByDescending(patch => patches.Count(other => (other - patch).LengthSquared <= fieldRange))
				.ThenBy(patch => (patch - from).LengthSquared)
				.First();

		// Without oil left to claim, a base out of space still needs room for more buildings: a new base right next
		// to the existing ones provides it.
		if (context.World.WorldTick - context.LastNoSpace >= context.Info.ApproachInterval)
			return null;

		var distance = 2 * context.Info.DefenseRadius;

		return context.World.Map.FindTilesInAnnulus(from, distance - 2, distance + 4)
			.Where(cell => this.IsFree(context, cell))
			.Select(cell => (CPos?)cell)
			.FirstOrDefault();
	}
}
