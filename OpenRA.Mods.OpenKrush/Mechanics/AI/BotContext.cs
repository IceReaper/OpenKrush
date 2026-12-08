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

namespace OpenRA.Mods.OpenKrush.Mechanics.AI;

using Common;
using Docking.Traits;
using Common.Traits;
using Managers;
using Oil.Traits;
using OpenRA.Traits;
using Traits;
using System.Collections.Immutable;

// What the managers share, rebuilt every think cycle: the bot's own actors, its money and what the managers tell each
// other. What it knows about everyone else is in Intel, the danger it reads from that in ThreatMap.
public sealed class BotContext
{
	// How far from an unreachable position to look for a reachable cell, in cells.
	private const int DestinationSearchRadius = 12;

	public readonly World World;
	public readonly Player Player;
	public readonly IBot Bot;
	public readonly KrushBotInfo Info;
	public readonly BotRoles Roles;
	public readonly PlayerResources Resources;
	public readonly ImmutableArray<CPos> SpawnPoints;

	public Actor[] Own = Array.Empty<Actor>();

	// The attacking squad on its way: where it is, where it goes, and how fast its slowest unit moves per tick.
	// Airstrikes are timed by it, see SuperweaponManager.
	public (WPos From, WPos Goal, int Speed)? Approach;

	// The least guarded oil field enemies hold the bot off from, while no free one is left: the army clears it, then
	// a mobile base claims it, see ExpansionManager.
	public (WPos Position, int Strength)? ContestedExpansion;

	// Whether a free oil field or, for a full base, free space waits for a mobile base. Set by the ExpansionManager.
	public bool ExpansionAvailable;

	// When a building last did not fit into a base, see BasePlanner: a full base is a reason to expand even without oil.
	public int LastNoSpace = int.MinValue;

	// The value of the airstrikes ready to fly, see SuperweaponManager. With them ready, the army attacks right away
	// if it has a chance at all; otherwise it sets AirstrikeAlone and the airstrikes fly on their own.
	public int ReadyAirstrikes;
	public bool AirstrikeAlone;

	// Tech bunkers no known hostile firepower defends any more, see BunkerGuards: technicians go only there.
	public readonly HashSet<Actor> SecuredBunkers = new();

	public CPos? BaseCenter;

	// Money the economy managers set aside this think cycle for what they could not afford yet. Managers acting
	// later only spend what is left, so oil and construction are not starved by unit production.
	public int Savings;

	// Tankers all working drillrigs need together, see TankersFor.
	public int TankersWanted;

	// The three most expensive combat units of each kind, like infantry and vehicles, buildable right now in any factory.
	// The army is built from these; anything older or cheaper counts as a weak unit.
	public HashSet<ActorInfo> StrongUnits = new();

	// Units a manager took over for a task of its own; the army leaves them alone.
	public readonly HashSet<Actor> Reserved = new();

	public readonly OilSites OilSites = new();
	public readonly Intel Intel;
	public readonly ThreatMap Threats;
	public readonly BotProduction Production;

	public BotContext(World world, Player player, IBot bot, KrushBotInfo info)
	{
		this.World = world;
		this.Player = player;
		this.Bot = bot;
		this.Info = info;
		this.Roles = new(world.Map.Rules);
		this.Resources = player.PlayerActor.Trait<PlayerResources>();
		this.SpawnPoints = Game.ModData.MapCache[world.Map.Uid].SpawnPoints;
		this.Intel = new(this);
		this.Threats = new(this);
		this.Production = new(this);
	}

	public int Cash => this.Resources.GetCashAndResources();

	public int Spendable => this.Cash - this.Savings;

	// Set by the EconomyManager: the income is not secured yet, so only the economy may spend money.
	public bool EconomyFirst;

	// Set by the EconomyManager: the economy waits for the next derrick.
	public bool WantsDerrick;

	// Derricks assigned to an oil patch and driving there. Set by the OilManager.
	public int DerricksOnTheirWay;

	// Drillrigs delivering oil: powered and served by a tanker. Set by the EconomyManager.
	public int WorkingDrillrigs;

	// Known oil patches near the bases nobody drills yet, counted by the OilManager.
	public int FreeOilPatches;

	public void Update()
	{
		this.Savings = 0;
		this.Reserved.RemoveWhere(actor => actor.IsDead || !actor.IsInWorld);
		this.Own = this.World.Actors.Where(actor => actor.Owner == this.Player && actor.IsInWorld && !actor.IsDead && actor.OccupiesSpace != null).ToArray();

		this.Intel.Update();

		this.StrongUnits = this.Production.UnitQueues()
			.SelectMany(queue => queue.BuildableItems())
			.Where(info => this.Roles.Is(info, BotRoles.Role.Combat))
			.Distinct()
			.GroupBy(info => info.TraitInfo<BuildableInfo>().Queue.FirstOrDefault())
			.SelectMany(group => group.OrderByDescending(this.Cost).Take(3))
			.ToHashSet();

		var baseCenter = this.Bases().MinByOrDefault(actor => actor.ActorID)
			?? this.OwnWith(BotRoles.Role.MobileBase).MinByOrDefault(actor => actor.ActorID);

		if (baseCenter != null)
			this.BaseCenter = baseCenter.Location;
		else if (this.BaseCenter == null)
			this.BaseCenter = this.Player.HomeLocation;

		this.OilSites.Update(this);
	}

	public IEnumerable<Actor> Bases()
	{
		return this.OwnWith(BotRoles.Role.BaseCenter | BotRoles.Role.Building);
	}

	public IEnumerable<Actor> OwnWith(BotRoles.Role role)
	{
		return this.Own.Where(actor => this.Roles.Is(actor.Info, role));
	}

	// A drillrig only pays off with a power station close by, otherwise tankers spend their time driving.
	public bool IsPowered(Actor drillrig)
	{
		return this.OilSites.IsPowered(drillrig);
	}

	public int Cost(ActorInfo info)
	{
		return info.TraitInfoOrDefault<ValuedInfo>()?.Cost ?? 0;
	}

	public void Order(string order, Actor subject, Target target, bool queued = false)
	{
		this.Bot.QueueOrder(new(order, subject, target, queued));
	}

	public void Move(Actor subject, WPos position)
	{
		this.Order("Move", subject, Target.FromCell(this.World, this.Destination(subject, position)));
	}

	public void AttackMove(Actor subject, WPos position)
	{
		this.Order("AttackMove", subject, Target.FromCell(this.World, this.Destination(subject, position)));
	}

	// Positions come from straight lines and actor centers, so they may lie on a cliff, across water or under a
	// building. Sent there, a unit drives as far as it gets and stays: the nearest cell it can reach and stand on
	// is used instead, which makes it drive around the obstacle.
	private CPos Destination(Actor subject, WPos position)
	{
		var map = this.World.Map;
		var cell = map.CellContaining(position);

		if (subject.TraitOrDefault<Mobile>() is not { } mobile)
			return cell;

		var pathFinder = this.World.WorldActor.Trait<IPathFinder>();

		foreach (var candidate in map.FindTilesInCircle(cell, BotContext.DestinationSearchRadius))
		{
			if (mobile.CanEnterCell(candidate, subject, BlockedByActor.Immovable) && pathFinder.PathExistsForLocomotor(mobile.Locomotor, subject.Location, candidate))
				return candidate;
		}

		return cell;
	}

	// Tankers one drillrig keeps busy: ideally the next one arrives just when the previous one leaves. A tanker
	// blocks the drillrig while docking, loading and undocking, and the power station while unloading; the slower
	// of both sets the pace, the whole round trip divided by it gives the number of tankers. At least two, so the
	// drillrig never waits for its only tanker.
	public int TankersFor(Actor drillrig)
	{
		var station = this.OilSites.Of(drillrig)?.PowerStation;
		var tanker = this.Production.Buildable(BotRoles.Role.Tanker) ?? this.OwnWith(BotRoles.Role.Tanker).Select(actor => actor.Info).FirstOrDefault();

		if (station == null || tanker == null)
			return 2;

		var tankerInfo = tanker.TraitInfo<TankerInfo>();
		var stationInfo = station.Info.TraitInfo<PowerStationInfo>();
		var speed = Math.Max(1, tanker.TraitInfoOrDefault<MobileInfo>()?.Speed ?? 1);

		// Docking drags the tanker in and out.
		var atDrillrig = tankerInfo.Capacity / Math.Max(1, drillrig.Info.TraitInfo<DrillrigInfo>().Rate)
			+ 2 * (drillrig.Info.TraitInfoOrDefault<DockInfo>()?.DragLength ?? 0);

		var atStation = tankerInfo.Capacity / Math.Max(1, stationInfo.Amount) * stationInfo.Delay
			+ 2 * (station.Info.TraitInfoOrDefault<DockInfo>()?.DragLength ?? 0);

		// Roads are rarely straight: a quarter on top of the straight way.
		var travel = 2 * (station.CenterPosition - drillrig.CenterPosition).HorizontalLength / speed * 5 / 4;
		var pace = Math.Max(1, Math.Max(atDrillrig, atStation));

		// Rounded down: a tanker more than the slowest dock keeps busy only waits in line.
		return Math.Clamp((atDrillrig + atStation + travel) / pace, 1, 6);
	}

	public bool IsIrreplaceable(Actor unit)
	{
		return this.Roles.Is(unit.Info, BotRoles.Role.Irreplaceable);
	}

	public bool IsPrecious(Actor unit)
	{
		return this.IsIrreplaceable(unit) || unit.TraitOrDefault<Veterancy.Traits.Veterancy>() is { Level: > 0 };
	}

	// Losses are cheap to replace and money waits to be spent.
	public bool Rich => this.Spendable >= this.Info.SurplusCash;

	public bool IsWeak(Actor unit)
	{
		return this.StrongUnits.Count > 0 && !this.StrongUnits.Contains(unit.Info) && !this.IsPrecious(unit);
	}

	// Firepower which shoots at the bot's units around a position: visible enemies, and neutral towers and creeps, which
	// stay where they are and are known once their location is explored.
	// Allied bots attack together and help each other's bases.
	public IEnumerable<ArmyManager> AlliedArmies()
	{
		return this.World.Players.Where(player => player != this.Player && player.IsAlliedWith(this.Player))
			.SelectMany(player => player.PlayerActor.TraitsImplementing<KrushBot>())
			.Select(bot => bot.Army)
			.OfType<ArmyManager>();
	}

	// Follows the path cell by cell from waypoint to waypoint: a single move would let the pathfinder take the
	// shortest way, straight through the dangers. Further orders are queued after it, when it returns true.
	public bool MoveAlong(Actor subject, CPos[] path)
	{
		const int Step = 6;

		for (var i = Step; i < path.Length; i += Step)
			this.Order("Move", subject, Target.FromCell(this.World, path[i]), i > Step);

		return path.Length > Step;
	}

	public IEnumerable<SuperweaponManager> AlliedSuperweapons()
	{
		return this.World.Players.Where(player => player != this.Player && player.IsAlliedWith(this.Player))
			.SelectMany(player => player.PlayerActor.TraitsImplementing<KrushBot>())
			.Select(bot => bot.Superweapons)
			.OfType<SuperweaponManager>();
	}

	public static int HealthPercent(Actor actor)
	{
		var health = actor.TraitOrDefault<IHealth>();

		return health == null || health.MaxHP == 0 ? 100 : health.HP * 100 / health.MaxHP;
	}
}
