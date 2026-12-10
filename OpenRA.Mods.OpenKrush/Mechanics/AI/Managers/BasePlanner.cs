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
using Oil.Traits;
using OpenRA.Traits;
using LineOfFire;
using Researching.LobbyOptions;
using Terrain.Traits;
using Researching.Traits;
using Role = BotRoles.Role;

// Decides what a base builds next and where: economy first, then defenses on the ways in, research, factories. It
// remembers what did not fit, so a full base plans something else meanwhile.
public class BasePlanner
{
	private readonly Dictionary<Actor, (int Tick, CPos[] Cells)> approaches = new();

	// When a factory last did not fit into a base other than the main one.
	private int factoryWithoutSpace = int.MinValue;

	// Buildings which did not fit into a base recently: the base plans the next wish instead of trying the same one
	// over and over. A full base is also a reason to expand, even without oil to expand to.
	private readonly Dictionary<(Actor Base, ActorInfo Building), int> noSpace = new();

	public static int GrownRadius(BotContext context)
	{
		return context.Info.DefenseRadius * 3 / 2;
	}

	public bool NoSpace(BotContext context, Actor baseCenter, ActorInfo building)
	{
		return this.noSpace.TryGetValue((baseCenter, building), out var tick) && context.World.WorldTick - tick < context.Info.ApproachInterval;
	}

	// Buildings which did not fit long enough ago get another try.
	public void Forget(BotContext context)
	{
		foreach (var entry in this.noSpace.Where(entry => !this.NoSpace(context, entry.Key.Base, entry.Key.Building)).ToArray())
			this.noSpace.Remove(entry.Key);
	}

	// A factory not fitting into an outpost goes to the main base instead, see Plan.
	public void DidNotFit(BotContext context, Actor baseCenter, ActorInfo building, bool factoryOutside)
	{
		this.noSpace[(baseCenter, building)] = context.World.WorldTick;
		context.LastNoSpace = context.World.WorldTick;

		if (factoryOutside)
			this.factoryWithoutSpace = context.World.WorldTick;
	}

	// The wish list of a base, most important first. Returns what to build and where to place it close to.
	// Outposts only secure their oil: power stations and defenses. Production and research stay in the main base.
	public (ActorInfo Building, CPos Anchor)? Plan(BotContext context, Actor baseCenter, Actor main, ActorInfo[] buildables)
	{
		var isMain = baseCenter == main;

		// What a full base built further out still belongs to it.
		var radius = BasePlanner.GrownRadius(context) * BasePlanner.GrownRadius(context);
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
			var bases = context.Bases().ToArray();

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

			// Without it there are no towers.
			var unlocker = Pick(Role.DefenseUnlocker);

			if (unlocker != null && !context.OwnWith(Role.DefenseUnlocker).Any())
				return (unlocker, baseCenter.Location);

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
		var defenseLevel = defense == null ? 0 : BasePlanner.Level(defense);
		var ring = defenseLevel < BasePlanner.BestTowerLevel(context) ? 1 : context.Info.DefensesPerBase * Math.Clamp(approaches.Length, 1, 2);

		if (defense != null && towers.Count(tower => BasePlanner.Level(tower.Info) >= defenseLevel) < ring)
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
		// and the army size, preferring the kind the bot has the fewest of. A fully researched headquarters, factory
		// of each kind and tower unlocking building are worth more than copies, and the superweapon comes first,
		// unless the money cannot go anywhere else.
		ActorInfo? ExtraFactory()
		{
			if (context.OwnWith(Role.Combat).Count() >= context.Info.MaximumUnits)
				return null;

			// A second base claims more oil and is worth more than a second factory.
			if (context.Bases().Count() < 2 && context.ExpansionAvailable)
				return null;

			if (!context.Rich)
			{
				if (superweapon != null && !context.OwnWith(Role.Superweapon).Any())
					return null;

				var coreResearched = context.OwnWith(Role.Building)
					.Where(actor => context.Roles.IsAny(actor.Info, Role.Core))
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
		var othersFull = context.Bases().Count() == 1 || context.World.WorldTick - this.factoryWithoutSpace < context.Info.FullBaseMemory;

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
}
