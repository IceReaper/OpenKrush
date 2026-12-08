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
using Construction.Orders;
using Construction.Traits;
using Docking.Traits;
using Oil.Traits;
using OpenRA.Traits;
using LineOfFire;
using Researching.LobbyOptions;
using Terrain.Traits;
using Researching.Traits;
using Role = BotRoles.Role;

public interface IBotManager
{
	void Tick(BotContext context);
}

// Deploys mobile bases, expands to oil fields and decides which building to construct next.
public class BaseManager : IBotManager
{
	private readonly Dictionary<Actor, CPos> expansions = new();
	private readonly Dictionary<Actor, (int Tick, CPos[] Cells)> approaches = new();
	private int lastExpansion;

	// When a factory last did not fit into a base other than the main one.
	private int factoryWithoutSpace = int.MinValue;

	// Buildings which did not fit into a base recently: the base plans the next wish instead of trying the same one
	// over and over. A full base is also a reason to expand, even without oil to expand to.
	private readonly Dictionary<(Actor Base, ActorInfo Building), int> noSpace = new();
	private int lastNoSpace = int.MinValue;
	private int? baseCenterLost;

	public void Tick(BotContext context)
	{
		context.ContestedExpansion = this.Bases(context).Any() && this.FindExpansion(context, context.BaseCenter ?? context.Player.HomeLocation) == null
			? this.ContestedField(context)
			: null;

		this.ProduceMobileBases(context);
		this.HandleMobileBases(context);
		this.Construct(context);
		this.SellDepletedDrillrigs(context);
	}

	private IEnumerable<Actor> Bases(BotContext context)
	{
		return context.OwnWith(Role.BaseCenter | Role.Building);
	}

	// Bases keep getting added during the whole game: more oil fields mean more income and more fronts. The bot
	// expands whenever it can, next to defending and attacking: a free oil field without enemies around, no base
	// under attack, and the money for it. Plenty of money sends several mobile bases at once, each to its own field.
	private void ProduceMobileBases(BotContext context)
	{
		var bases = this.Bases(context).ToArray();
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

		var hasBase = this.Bases(context).Any();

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
				var site = oil == null ? null : BaseManager.DeploySpot(context, mobileBase, oil.Value);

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
			var spot = BaseManager.DeploySpot(context, mobileBase, target);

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

		var spot = BaseManager.DeploySpot(context, mobileBase, near);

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

		return this.Bases(context).All(actor => (actor.Location - cell).LengthSquared > fieldRange)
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
			.Where(cell => this.Bases(context).All(actor => (actor.Location - cell).LengthSquared > fieldRange))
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
		if (context.World.WorldTick - this.lastNoSpace >= context.Info.ApproachInterval)
			return null;

		var distance = 2 * context.Info.DefenseRadius;

		return context.World.Map.FindTilesInAnnulus(from, distance - 2, distance + 4)
			.Where(cell => this.IsFree(context, cell))
			.Select(cell => (CPos?)cell)
			.FirstOrDefault();
	}

	private void Construct(BotContext context)
	{
		foreach (var entry in this.noSpace.Where(entry => !this.NoSpace(context, entry.Key.Base, entry.Key.Building)).ToArray())
			this.noSpace.Remove(entry.Key);

		var bases = this.Bases(context).ToArray();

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
				var fitting = buildables.Where(info => !this.NoSpace(context, baseCenter, info)).ToArray();
				var plan = this.Plan(context, baseCenter, main, fitting);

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
					this.noSpace[(baseCenter, plan.Value.Building)] = context.World.WorldTick;
					this.lastNoSpace = context.World.WorldTick;

					if (baseCenter != main && context.Roles.Is(plan.Value.Building, Role.UnitProducer))
						this.factoryWithoutSpace = context.World.WorldTick;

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

	private static int GrownRadius(BotContext context)
	{
		return context.Info.DefenseRadius * 3 / 2;
	}

	private bool NoSpace(BotContext context, Actor baseCenter, ActorInfo building)
	{
		return this.noSpace.TryGetValue((baseCenter, building), out var tick) && context.World.WorldTick - tick < context.Info.ApproachInterval;
	}

	// The wish list of a base, most important first. Returns what to build and where to place it close to.
	// Outposts only secure their oil: power stations and defenses. Production and research stay in the main base.
	private (ActorInfo Building, CPos Anchor)? Plan(BotContext context, Actor baseCenter, Actor main, ActorInfo[] buildables)
	{
		var isMain = baseCenter == main;

		// What a full base built further out still belongs to it.
		var radius = BaseManager.GrownRadius(context) * BaseManager.GrownRadius(context);
		var inBase = context.OwnWith(Role.Building).Where(actor => (actor.Location - baseCenter.Location).LengthSquared <= radius).ToArray();

		ActorInfo? Pick(Role role, Func<ActorInfo, bool>? filter = null)
		{
			return buildables.Where(info => context.Roles.Is(info, role) && (filter == null || filter(info))).MaxByOrDefault(context.Cost);
		}

		// Every drillrig needs a power station to deliver its oil to.
		var powerStation = Pick(Role.PowerStation);

		if (powerStation != null)
		{
			// Drillrigs may stand outside the base: the base closest to one builds its power station.
			var bases = this.Bases(context).ToArray();

			var lonelyDrillrig = context.OwnWith(Role.Drillrig)
				.Where(context.OilSites.NeedsPowerStation)
				.FirstOrDefault(drillrig => bases.MinBy(other => (other.Location - drillrig.Location).LengthSquared) == baseCenter);

			if (lonelyDrillrig != null)
				return (powerStation, lonelyDrillrig.Location);
		}

		if (context.EconomyFirst)
			return this.PlanEconomy(context, isMain, baseCenter, buildables, inBase);

		if (isMain)
		{
			// One factory of every kind, so all unit types become available.
			var factory = buildables.Where(info => context.Roles.Is(info, Role.UnitProducer))
				.Where(info => inBase.All(actor => actor.Info != info))
				.MinByOrDefault(context.Cost);

			if (factory != null)
				return (factory, baseCenter.Location);

			var firstLab = Pick(Role.ResearchLab);

			if (firstLab != null && !context.OwnWith(Role.ResearchLab).Any())
				return (firstLab, baseCenter.Location);

			var repairBay = Pick(Role.RepairBay);

			if (repairBay != null
				&& inBase.All(actor => !context.Roles.Is(actor.Info, Role.RepairBay))
				&& context.OwnWith(Role.Combat | Role.Repairable).Count() >= 3)
				return (repairBay, baseCenter.Location);
		}

		// The superweapon belongs into the main base, or any other one when it does not fit there. With money to
		// spare, it does not wait for the defenses.
		var superweapon = Pick(Role.Superweapon);
		var superweaponHere = superweapon != null && !context.OwnWith(Role.Superweapon).Any() && (isMain || this.NoSpace(context, main, superweapon));

		if (context.Rich && superweaponHere)
			return (superweapon!, baseCenter.Location);

		// Every kind of alternative energy is wanted, the missing kinds first.
		var trickler = buildables.Where(info => context.Roles.Is(info, Role.CashTrickler))
			.OrderBy(info => context.OwnWith(Role.CashTrickler).Any(actor => actor.Info == info) ? 1 : 0)
			.ThenByDescending(context.Cost)
			.FirstOrDefault();

		var repairBayInfo = Pick(Role.RepairBay);

		if (trickler != null && inBase.All(actor => !context.Roles.Is(actor.Info, Role.CashTrickler)))
			return (trickler, baseCenter.Location);

		var defense = Pick(Role.Defense);

		var towers = inBase.Where(actor => context.Roles.Is(actor.Info, Role.Defense)).ToArray();
		var approaches = this.Approaches(context, baseCenter, inBase);

		// A ring of towers at the edge of the base, spread over the ways the enemy can come in. While better towers
		// are still to come, one tower has to do and the money goes into research instead.
		var defenseLevel = defense == null ? 0 : BaseManager.Level(defense);
		var ring = defenseLevel < BaseManager.BestTowerLevel(context) ? 1 : context.Info.DefensesPerBase * Math.Clamp(approaches.Length, 1, 2);

		if (defense != null && towers.Count(tower => BaseManager.Level(tower.Info) >= defenseLevel) < ring)
		{
			var anchor = approaches.Length == 0
				? baseCenter.Location
				: approaches.MinBy(approach => towers.Count(tower => (tower.Location - approach).LengthSquared <= 36));

			return (defense, anchor);
		}

		// Late game: spare money goes into more income and faster production.
		bool Rich(ActorInfo info)
		{
			return context.WorkingDrillrigs >= context.Info.ResearchDrillrigs && context.Spendable >= 2 * context.Cost(info);
		}

		if (trickler != null
			&& inBase.Count(actor => context.Roles.Is(actor.Info, Role.CashTrickler)) < context.Info.CashTricklersPerBase
			&& context.Spendable >= context.Cost(trickler))
			return (trickler, baseCenter.Location);

		var walls = this.PlanWall(context, baseCenter, buildables, towers);

		if (walls != null)
			return walls;

		// Money piling up means the factories cannot spend it fast enough: another one, without any limit but space
		// and the army size, preferring the kind the bot has the fewest of. A fully researched headquarters and
		// factory of each kind are worth more than copies, and the superweapon comes first, unless the money cannot
		// go anywhere else.
		ActorInfo? ExtraFactory()
		{
			if (context.OwnWith(Role.Combat).Count() >= context.Info.MaximumUnits)
				return null;

			// A second base claims more oil and is worth more than a second factory.
			if (this.Bases(context).Count() < 2 && this.FindExpansion(context, baseCenter.Location) != null)
				return null;

			if (!context.Rich)
			{
				if (superweapon != null && !context.OwnWith(Role.Superweapon).Any())
					return null;

				var coreResearched = context.OwnWith(Role.Building)
					.Where(actor => context.Roles.IsAny(actor.Info, Role.BaseCenter | Role.UnitProducer))
					.All(actor => actor.TraitOrDefault<Researchable>() is not { IsTraitDisabled: false } researchable || researchable.Level >= researchable.MaxLevel);

				if (!coreResearched)
					return null;
			}

			return buildables.Where(info => context.Roles.Is(info, Role.UnitProducer) && (context.Rich || Rich(info)))
				.OrderBy(info => context.OwnWith(Role.Building).Count(actor => actor.Info == info))
				.ThenBy(context.Cost)
				.FirstOrDefault();
		}

		if (!isMain && superweaponHere)
			return (superweapon!, baseCenter.Location);

		if (!isMain)
			return ExtraFactory() is { } outpostFactory ? (outpostFactory, baseCenter.Location) : null;

		var lab = Pick(Role.ResearchLab);

		if (lab != null && context.OwnWith(Role.ResearchLab).Count() < context.Info.ResearchLabs && Rich(lab))
			return (lab, baseCenter.Location);

		if (superweapon != null && !context.OwnWith(Role.Superweapon).Any())
			return (superweapon, baseCenter.Location);

		// Extra factories rather go to the other bases, so the main base does not grow huge and the units start
		// closer to the front. Only when none is left there, the main base takes them.
		var othersFull = this.Bases(context).Count() == 1 || context.World.WorldTick - this.factoryWithoutSpace < context.Info.FullBaseMemory;

		if (othersFull && ExtraFactory() is { } extraFactory)
			return (extraFactory, baseCenter.Location);

		var bays = context.OwnWith(Role.RepairBay).Count();

		if (repairBayInfo != null && bays < context.Info.RepairBays && context.OwnWith(Role.Combat | Role.Repairable).Count() >= 10 * bays && Rich(repairBayInfo))
			return (repairBayInfo, baseCenter.Location);

		return null;
	}

	// Where the enemies' ways into the base cross its edge, just outside the outermost building. The ways are
	// searched with the pathfinder, so cliffs and water count, not the straight line.
	private CPos[] Approaches(BotContext context, Actor baseCenter, Actor[] inBase)
	{
		if (this.approaches.TryGetValue(baseCenter, out var known) && context.World.WorldTick - known.Tick < context.Info.ApproachInterval)
			return known.Cells;

		var map = context.World.Map;
		var origin = baseCenter.Location;
		var extent = inBase.Select(actor => (actor.Location - origin).Length).DefaultIfEmpty(0).Max();
		var ring = Math.Min(extent + 2, context.Info.DefenseRadius - 2);

		var walker = context.World.Actors.FirstOrDefault(
			actor => actor.Owner == context.Player
				&& actor.IsInWorld
				&& !actor.IsDead
				&& actor.Info.HasTraitInfo<MobileInfo>()
				&& !context.Roles.Is(actor.Info, Role.Aircraft)
		);

		var pathFinder = context.World.WorldActor.Trait<IPathFinder>();
		var sources = new List<CPos>();
		var cells = new List<CPos>();

		foreach (var enemy in context.Intel.EnemyTargets(baseCenter.CenterPosition).Select(map.CellContaining))
		{
			// One way per enemy base is enough.
			if (sources.Any(source => (source - enemy).LengthSquared <= context.Info.DefenseRadius * context.Info.DefenseRadius))
				continue;

			sources.Add(enemy);

			// Buildings are ignored: they come and go, the terrain stays.
			var path = walker == null ? null : pathFinder.FindPathToTargetCell(walker, new[] { enemy }, origin, BlockedByActor.None);

			// The path leads from the target back to the source, so it starts in the base.
			var approach = path?.Select(cell => (CPos?)cell).FirstOrDefault(cell => (cell!.Value - origin).LengthSquared >= ring * ring);

			if (approach == null)
			{
				var direction = enemy - origin;
				approach = origin + direction * ring / Math.Max(direction.Length, 1);
			}

			if (map.Contains(approach.Value) && cells.All(cell => (cell - approach.Value).LengthSquared > 16))
				cells.Add(approach.Value);

			if (sources.Count >= 4)
				break;
		}

		this.approaches[baseCenter] = (context.World.WorldTick, cells.ToArray());

		return cells.ToArray();
	}

	private static int Level(ActorInfo info)
	{
		return info.TraitInfoOrDefault<TechLevelBuildableInfo>()?.Level ?? 0;
	}

	// The level of the best tower the tech limit allows, of those the bot's buildings lead to.
	private static int BestTowerLevel(BotContext context)
	{
		var limit = context.World.WorldActor.TraitOrDefault<TechLimit>()?.Limit ?? int.MaxValue;

		var provided = context.OwnWith(Role.Building)
			.SelectMany(actor => actor.TraitsImplementing<ProvidesPrerequisite>())
			.SelectMany(provides => provides.ProvidesPrerequisites)
			.ToHashSet();

		return context.World.Map.Rules.Actors.Values.Where(info => context.Roles.Is(info, Role.Defense))
			.Select(info => info.TraitInfoOrDefault<TechLevelBuildableInfo>())
			.Where(buildable => buildable != null && buildable.Level > 0 && buildable.Level <= limit)
			.Where(buildable => buildable!.Prerequisites.Where(prerequisite => !prerequisite.StartsWith('~') && !prerequisite.StartsWith('!')).All(provided.Contains))
			.Select(buildable => buildable!.Level)
			.DefaultIfEmpty(0)
			.Max();
	}

	// A short wall right in front of every tower which fires over it, across the way the enemy comes from: the
	// enemy is held up while still in reach. Towers firing straight would only hit their own wall. Walls only
	// connect along a row or a column, so both ends are placed on one line and the segments in between follow.
	private (ActorInfo Building, CPos Anchor)? PlanWall(BotContext context, Actor baseCenter, ActorInfo[] buildables, Actor[] towers)
	{
		var wall = buildables.Where(info => info.HasTraitInfo<LineBuildInfo>()).MinByOrDefault(context.Cost);

		if (wall == null || context.Spendable < context.Cost(wall))
			return null;

		var buildingInfo = wall.TraitInfo<BuildingInfo>();

		bool HasWall(CPos cell)
		{
			return context.World.ActorMap.GetActorsAt(cell).Any(actor => actor.Info.HasTraitInfo<LineBuildNodeInfo>());
		}

		bool CanPlace(CPos cell)
		{
			return context.World.CanPlaceBuilding(cell, wall, buildingInfo, null) && buildingInfo.IsCloseEnoughToBase(context.World, context.Player, wall, cell);
		}

		foreach (var tower in towers.Where(actor => actor.TraitsImplementing<Armament>().All(armament => LineOfFire.FiresOver(armament.Weapon))))
		{
			var towerCell = context.World.Map.CellContaining(tower.CenterPosition);
			var outward = towerCell - baseCenter.Location;

			var front = Math.Abs(outward.X) >= Math.Abs(outward.Y)
				? new CVec(Math.Sign(outward.X), 0)
				: new CVec(0, Math.Sign(outward.Y));

			if (front == CVec.Zero)
				continue;

			var side = new CVec(front.Y, front.X);
			var middle = towerCell + front * 2;

			foreach (var end in new[] { middle + side * 2, middle - side * 2 })
			{
				if (!HasWall(end) && CanPlace(end))
					return (wall, end);
			}
		}

		return null;
	}

	// While the income is not secured, only what leads to it gets built.
	private (ActorInfo Building, CPos Anchor)? PlanEconomy(BotContext context, bool isMain, Actor baseCenter, ActorInfo[] buildables, Actor[] inBase)
	{
		if (isMain && !context.OwnWith(Role.OilProducer).Any())
		{
			var oilFactory = buildables.Where(info => context.Roles.Is(info, Role.OilProducer)).MinByOrDefault(context.Cost);

			// Not available yet: the factories it depends on come first.
			oilFactory ??= buildables.Where(info => context.Roles.Is(info, Role.UnitProducer))
				.Where(info => inBase.All(actor => actor.Info != info))
				.MinByOrDefault(context.Cost);

			if (oilFactory != null)
				return (oilFactory, baseCenter.Location);
		}

		if (context.OwnWith(Role.Drillrig).Any() || context.OwnWith(Role.Derrick).Any() || context.FreeOilPatches > 0)
			return null;

		var trickler = buildables.Where(info => context.Roles.Is(info, Role.CashTrickler)).MaxByOrDefault(context.Cost);

		return trickler != null ? (trickler, baseCenter.Location) : null;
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

		foreach (var cell in Cells(context.Info.DefenseRadius).Concat(Cells(BaseManager.GrownRadius(context))))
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

	private void SellDepletedDrillrigs(BotContext context)
	{
		foreach (var actor in context.OwnWith(Role.Drillrig))
		{
			var drillrig = actor.Trait<Drillrig>();
			var dock = actor.TraitOrDefault<Dock>();

			// A disabled dock means the drillrig is still under construction.
			if (drillrig.Current <= 0 && dock is { IsTraitDisabled: false })
				context.Bot.QueueOrder(new(SellOrderGenerator.Id, actor, false));
		}
	}
}
