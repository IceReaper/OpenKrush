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

// Everything the managers know about the world, rebuilt every think cycle. Enemy information is limited to what
// a human player in the same seat could know: actors currently in sight, buildings remembered under fog and
// the spawn points shown in the lobby.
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
	public Actor[] VisibleEnemies = Array.Empty<Actor>();
	public FrozenActor[] RememberedEnemyBuildings = Array.Empty<FrozenActor>();
	public Actor[] KnownOilPatches = Array.Empty<Actor>();
	public Actor[] KnownNeutralBuildings = Array.Empty<Actor>();

	// The attacking squad on its way: where it is, where it goes, and how fast its slowest unit moves per tick.
	// Airstrikes are timed by it, see SuperweaponManager.
	public (WPos From, WPos Goal, int Speed)? Approach;

	// The value of the airstrikes ready to fly, see SuperweaponManager. With them ready, the army attacks right away
	// if it has a chance at all; otherwise it sets AirstrikeAlone and the airstrikes fly on their own.
	public int ReadyAirstrikes;
	public bool AirstrikeAlone;

	// Tech bunkers no known hostile firepower defends any more, see ArmyManager.GuardBunkers: technicians go only there.
	public readonly HashSet<Actor> SecuredBunkers = new();

	// Where any player's buildings are known to stand: visible ones, and the last seen state under the fog.
	public WPos[] KnownBuildings = Array.Empty<WPos>();
	public CPos? BaseCenter;

	// Money the economy managers set aside this think cycle for what they could not afford yet. Managers acting
	// later only spend what is left, so oil and construction are not starved by unit production.
	public int Savings;

	// Tankers all working drillrigs need together, see TankersFor.
	public int TankersWanted;

	// The three most expensive combat units buildable right now per production queue. The army is built from
	// these; anything older or cheaper counts as a weak unit.
	public HashSet<ActorInfo> StrongUnits = new();

	// Units a manager took over for a task of its own; the army leaves them alone.
	public readonly HashSet<Actor> Reserved = new();

	public readonly OilSites OilSites = new();

	public BotContext(World world, Player player, IBot bot, KrushBotInfo info)
	{
		this.World = world;
		this.Player = player;
		this.Bot = bot;
		this.Info = info;
		this.Roles = new(world.Map.Rules);
		this.Resources = player.PlayerActor.Trait<PlayerResources>();
		this.SpawnPoints = Game.ModData.MapCache[world.Map.Uid].SpawnPoints;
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

		// Player and world actors have no position and are no targets.
		this.VisibleEnemies = this.World.Actors.Where(
				actor => actor.IsInWorld
					&& !actor.IsDead
					&& actor.OccupiesSpace != null
					&& actor.Owner.RelationshipWith(this.Player) == PlayerRelationship.Enemy
					&& !actor.Owner.NonCombatant
					&& actor.CanBeViewedByPlayer(this.Player)
			)
			.ToArray();

		this.RememberedEnemyBuildings = this.Player.FrozenActorLayer?.FrozenActorsInRegion(this.World.Map.AllCells)
				.Where(
					frozen => frozen.Owner.RelationshipWith(this.Player) == PlayerRelationship.Enemy
						&& !frozen.Owner.NonCombatant
						&& this.Roles.Is(frozen.Info, BotRoles.Role.Building)
				)
				.ToArray()
			?? Array.Empty<FrozenActor>();

		// Oil patches and neutral buildings are part of the map: once their location is explored, they are known.
		this.KnownOilPatches = this.World.ActorsHavingTrait<OilPatch>()
			.Where(actor => !actor.IsDead && this.Player.Shroud.IsExplored(actor.CenterPosition))
			.ToArray();

		this.KnownNeutralBuildings = this.World.Actors.Where(
				actor => actor.IsInWorld
					&& !actor.IsDead
					&& actor.Owner.NonCombatant
					&& this.Roles.Is(actor.Info, BotRoles.Role.Building)
					&& this.Player.Shroud.IsExplored(actor.CenterPosition)
			)
			.ToArray();

		this.StrongUnits = this.UnitQueues()
			.SelectMany(queue => queue.BuildableItems())
			.Where(info => this.Roles.Is(info, BotRoles.Role.Combat))
			.Distinct()
			.GroupBy(info => info.TraitInfo<BuildableInfo>().Queue.FirstOrDefault())
			.SelectMany(group => group.OrderByDescending(this.Cost).Take(3))
			.ToHashSet();

		// Oil patches are buildings too, but they are what gets built on.
		this.KnownBuildings = this.World.Actors.Where(
				actor => actor.IsInWorld
					&& !actor.IsDead
					&& this.Roles.Is(actor.Info, BotRoles.Role.Building)
					&& !actor.Info.HasTraitInfo<OilPatchInfo>()
					&& actor.CanBeViewedByPlayer(this.Player)
			)
			.Select(actor => actor.CenterPosition)
			.Concat(
				this.Player.FrozenActorLayer?.FrozenActorsInRegion(this.World.Map.AllCells)
					.Where(frozen => frozen.Visible && this.Roles.Is(frozen.Info, BotRoles.Role.Building) && !frozen.Info.HasTraitInfo<OilPatchInfo>())
					.Select(frozen => frozen.CenterPosition)
				?? Enumerable.Empty<WPos>()
			)
			.ToArray();

		var baseCenter = this.OwnWith(BotRoles.Role.BaseCenter | BotRoles.Role.Building).MinByOrDefault(actor => actor.ActorID)
			?? this.OwnWith(BotRoles.Role.MobileBase).MinByOrDefault(actor => actor.ActorID);

		if (baseCenter != null)
			this.BaseCenter = baseCenter.Location;
		else if (this.BaseCenter == null)
			this.BaseCenter = this.Player.HomeLocation;

		this.OilSites.Update(this);
	}

	public IEnumerable<Actor> OwnWith(BotRoles.Role role)
	{
		return this.Own.Where(actor => this.Roles.Is(actor.Info, role));
	}

	// Positions where enemies are known or expected to be, nearest first.
	// Drillrigs, also neutral ones, are buildings standing on their oil patch.
	public bool IsBuiltOn(WPos position, int cells)
	{
		var range = WDist.FromCells(cells).LengthSquared;

		return this.KnownBuildings.Any(building => (building - position).HorizontalLengthSquared <= range);
	}

	// Enemy strength is regional, like a heat map: what defends a spot is what stands near it, so a weak outpost is a
	// better target than a fortified main base. Every known enemy building is a candidate, rated by the known firepower
	// around it. Superweapons are points of interest.
	public IEnumerable<(WPos Target, int Strength, bool Important)> KnownEnemyTargets()
	{
		var important = this.VisibleEnemies.Where(actor => this.Roles.Is(actor.Info, BotRoles.Role.Superweapon))
			.Select(actor => actor.CenterPosition)
			.Concat(this.RememberedEnemyBuildings.Where(frozen => this.Roles.Is(frozen.Info, BotRoles.Role.Superweapon)).Select(frozen => frozen.CenterPosition))
			.ToHashSet();

		return this.KnownEnemyBuildings()
			.Select(building => building.Position)
			.Distinct()
			.Select(position => (position, this.EnemyStrengthAt(position), important.Contains(position)));
	}

	// The visible armed enemy units and the remembered enemy defenses within DefenseRadius of a position.
	public int EnemyStrengthAt(WPos position)
	{
		var range = WDist.FromCells(this.Info.DefenseRadius).LengthSquared;

		var army = this.VisibleEnemies.Where(
				actor => !this.Roles.Is(actor.Info, BotRoles.Role.Building)
					&& actor.Info.HasTraitInfo<AttackBaseInfo>()
					&& (actor.CenterPosition - position).HorizontalLengthSquared <= range
			)
			.Sum(actor => this.Cost(actor.Info));

		var defenses = this.RememberedEnemyBuildings.Where(
				frozen => frozen.Info.HasTraitInfo<AttackBaseInfo>() && (frozen.CenterPosition - position).HorizontalLengthSquared <= range
			)
			.Sum(frozen => this.Cost(frozen.Info));

		return army + defenses;
	}

	private IEnumerable<(Player Owner, WPos Position)> KnownEnemyBuildings()
	{
		return this.VisibleEnemies.Where(actor => this.Roles.Is(actor.Info, BotRoles.Role.Building))
			.Select(actor => (actor.Owner, actor.CenterPosition))
			.Concat(this.RememberedEnemyBuildings.Select(frozen => (frozen.Owner, frozen.CenterPosition)));
	}

	public IEnumerable<WPos> EnemyTargets(WPos from)
	{
		var known = this.KnownEnemyBuildings().Select(building => building.Position).ToArray();

		if (known.Length > 0)
			return known.OrderBy(position => (position - from).LengthSquared);

		// Nothing seen yet: scout the spawn points nobody of us is known to occupy.
		return this.SpawnPoints.Where(spawn => !this.Player.Shroud.IsVisible(spawn) || this.HasEnemyNear(this.World.Map.CenterOfCell(spawn)))
			.Where(spawn => (spawn - this.Player.HomeLocation).LengthSquared > 16)
			.Select(spawn => this.World.Map.CenterOfCell(spawn))
			.OrderBy(position => (position - from).LengthSquared);
	}

	public bool HasEnemyNear(WPos position, int cells = 8)
	{
		var range = WDist.FromCells(cells).LengthSquared;

		return this.VisibleEnemies.Any(actor => (actor.CenterPosition - position).HorizontalLengthSquared <= range);
	}

	// A drillrig only pays off with a power station close by, otherwise tankers spend their time driving.
	public bool IsPowered(Actor drillrig)
	{
		return this.OilSites.IsPowered(drillrig);
	}

	// The cheapest item of the role the bot can build right now, in any of its queues.
	public ActorInfo? Buildable(BotRoles.Role role)
	{
		return this.Player.PlayerActor.TraitsImplementing<ProductionQueue>()
			.Concat(this.UnitQueues())
			.Where(queue => queue.Enabled)
			.SelectMany(queue => queue.BuildableItems())
			.Where(info => this.Roles.Is(info, role))
			.MinByOrDefault(this.Cost);
	}

	// Everything in production or under construction, units and buildings.
	public IEnumerable<ProductionItem> AllQueued()
	{
		return this.Player.PlayerActor.TraitsImplementing<ProductionQueue>().Concat(this.UnitQueues()).SelectMany(queue => queue.AllQueued());
	}

	public IEnumerable<ProductionQueue> UnitQueues()
	{
		return this.Own.Where(actor => this.Roles.Is(actor.Info, BotRoles.Role.Building))
			.SelectMany(actor => actor.TraitsImplementing<ProductionQueue>())
			.Where(queue => queue.Enabled);
	}

	public int Queued(Func<ActorInfo, bool> predicate)
	{
		return this.UnitQueues().SelectMany(queue => queue.AllQueued()).Count(item => predicate(this.World.Map.Rules.Actors[item.Item]));
	}

	// Queues one unit matching the predicate in the first factory able to build it. Without the money for it,
	// the price is put on the savings instead.
	public bool TryProduce(Func<ActorInfo, bool> predicate, int reserve)
	{
		foreach (var queue in this.UnitQueues())
		{
			var item = queue.BuildableItems().Where(predicate).MaxByOrDefault(this.Cost);

			if (item == null)
				continue;

			if (this.Spendable < this.Cost(item) + reserve)
			{
				this.Savings += this.Cost(item);

				return false;
			}

			this.Bot.QueueOrder(OpenRA.Order.StartProduction(queue.Actor, item.Name, 1));
			this.Savings += this.Cost(item);

			return true;
		}

		return false;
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
		var tanker = this.Buildable(BotRoles.Role.Tanker) ?? this.OwnWith(BotRoles.Role.Tanker).Select(actor => actor.Info).FirstOrDefault();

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

	// Like a player, units do not walk into what can shoot them: they enter where the least known firepower reaches
	// their way, around the goal if need be, as long as the way at most doubles. Firepower is the towers the bot
	// remembers and the armed enemy units it sees, each reaching as far as its weapons plus a cell, or margin if that
	// is further. Ways are judged as straight lines, the pathfinder's actual route may differ a bit. Returns the point
	// to enter from, null to go straight, and the value of the firepower reaching the chosen way.
	// Known enemy towers and the enemy units in sight, with how far they reach: their weapon range and a cell more,
	// at least margin. Keyed by what they are, so the threat layers can follow them.
	private (object Key, WPos CenterPosition, long Reach, int Cost)[] Dangers(WDist margin)
	{
		long Reach(ActorInfo info)
		{
			var range = info.TraitInfos<ArmamentInfo>().Select(armament => armament.WeaponInfo?.Range.Length ?? 0).DefaultIfEmpty(0).Max();

			return range == 0 ? 0 : Math.Max(range + 1024, margin.Length);
		}

		return this.RememberedEnemyBuildings.Select(frozen => ((object)frozen, frozen.CenterPosition, Reach: Reach(frozen.Info), Cost: this.Cost(frozen.Info)))
			.Concat(
				this.VisibleEnemies.Where(actor => !this.Roles.Is(actor.Info, BotRoles.Role.Building))
					.Select(actor => ((object)actor, actor.CenterPosition, Reach: Reach(actor.Info), Cost: this.Cost(actor.Info)))
			)
			.Where(danger => danger.Reach > 0)
			.ToArray();
	}

	// Per cell, the value of the known dangers reaching it. Each danger is stamped around the cell it stands in and
	// only moved when it changes cell, appears or disappears, so the layer stays current at little cost.
	private sealed class ThreatLayer
	{
		public readonly CellLayer<int> Layer;
		public int Tick = -1;

		private readonly Dictionary<object, (CPos Cell, long Reach, int Cost)> stamps = new();

		public ThreatLayer(Map map)
		{
			this.Layer = new(map);
		}

		public void Update(Map map, (object Key, WPos CenterPosition, long Reach, int Cost)[] dangers)
		{
			var current = new Dictionary<object, (CPos Cell, long Reach, int Cost)>();

			foreach (var danger in dangers)
				current[danger.Key] = (map.CellContaining(danger.CenterPosition), danger.Reach, danger.Cost);

			foreach (var (key, stamp) in this.stamps.ToArray())
			{
				if (current.TryGetValue(key, out var now) && now == stamp)
					continue;

				this.Stamp(map, stamp, -1);
				this.stamps.Remove(key);
			}

			foreach (var (key, stamp) in current)
			{
				if (this.stamps.ContainsKey(key))
					continue;

				this.Stamp(map, stamp, 1);
				this.stamps[key] = stamp;
			}
		}

		private void Stamp(Map map, (CPos Cell, long Reach, int Cost) stamp, int sign)
		{
			var center = map.CenterOfCell(stamp.Cell);

			foreach (var cell in map.FindTilesInCircle(stamp.Cell, (int)((stamp.Reach + 1023) / 1024)))
			{
				if ((map.CenterOfCell(cell) - center).HorizontalLengthSquared <= stamp.Reach * stamp.Reach)
					this.Layer[cell] += sign * stamp.Cost;
			}
		}
	}

	private readonly Dictionary<int, ThreatLayer> threats = new();

	// Kept per margin and brought up to date at most once per tick.
	public CellLayer<int> Threat(WDist margin)
	{
		if (!this.threats.TryGetValue(margin.Length, out var threat))
			this.threats[margin.Length] = threat = new(this.World.Map);

		if (threat.Tick != this.World.WorldTick)
		{
			threat.Update(this.World.Map, this.Dangers(margin));
			threat.Tick = this.World.WorldTick;
		}

		return threat.Layer;
	}

	// The way the actor walks to the target, around known dangers wherever the map allows it, and the strongest
	// danger it still passes. Cells in reach of a danger cost the pathfinder far more than any detour.
	public (CPos[] Path, int Exposure)? SafePath(Actor actor, Actor target, WDist margin)
	{
		var threat = this.Threat(margin);
		var map = this.World.Map;

		int Cost(CPos cell)
		{
			return threat.Contains(cell) && threat[cell] > 0 ? 5000 + threat[cell] / 10 : 0;
		}

		// Buildings are entered from their edge: any cell around their footprint will do.
		var targets = map.FindTilesInAnnulus(map.CellContaining(target.CenterPosition), 1, 4);
		var path = this.World.WorldActor.Trait<IPathFinder>().FindPathToTargetCells(actor, actor.Location, targets, BlockedByActor.Immovable, Cost);

		if (path.Count == 0)
			return null;

		path.Reverse();

		return (path.ToArray(), this.Exposure(path, margin));
	}

	// The strongest danger reaching the path.
	public int Exposure(IEnumerable<CPos> path, WDist margin)
	{
		var threat = this.Threat(margin);

		return path.Where(threat.Contains).Select(cell => threat[cell]).DefaultIfEmpty(0).Max();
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

	public (WPos? Via, long Exposure) SafestWay(WPos from, WPos goal, WDist margin)
	{
		var dangers = this.Dangers(margin);

		long Exposure(WPos start, WPos end)
		{
			return dangers.Where(danger => BotContext.DistanceSquaredToSegment(danger.CenterPosition, start, end) <= danger.Reach * danger.Reach)
				.Sum(danger => (long)danger.Cost);
		}

		var direct = (goal - from).HorizontalLength;
		var best = (Via: (WPos?)null, Exposure: Exposure(from, goal), Length: (long)direct);
		var radius = WDist.FromCells(this.Info.DefenseRadius + 3).Length;
		var map = this.World.Map;

		for (var i = 0; i < 16; i++)
		{
			var point = goal + new WVec(0, -radius, 0).Rotate(WRot.FromYaw(new(i * 64)));

			if (!map.Contains(map.CellContaining(point)))
				continue;

			var length = (long)(point - from).HorizontalLength + radius;

			if (length > 2L * direct)
				continue;

			var exposure = Exposure(from, point) + Exposure(point, goal);

			if (exposure < best.Exposure || (exposure == best.Exposure && length < best.Length))
				best = (point, exposure, length);
		}

		return (best.Via, best.Exposure);
	}

	private static long DistanceSquaredToSegment(WPos point, WPos start, WPos end)
	{
		var segment = end - start;
		var offset = point - start;
		var length = (long)segment.X * segment.X + (long)segment.Y * segment.Y;
		var t = length == 0 ? 0 : Math.Clamp(((long)offset.X * segment.X + (long)offset.Y * segment.Y) * 1024 / length, 0, 1024);
		var dx = offset.X - segment.X * t / 1024;
		var dy = offset.Y - segment.Y * t / 1024;

		return dx * dx + dy * dy;
	}

	public IEnumerable<SuperweaponManager> AlliedSuperweapons()
	{
		return this.World.Players.Where(player => player != this.Player && player.IsAlliedWith(this.Player))
			.SelectMany(player => player.PlayerActor.TraitsImplementing<KrushBot>())
			.Select(bot => bot.Superweapons)
			.OfType<SuperweaponManager>();
	}

	public int HostileStrengthNear(WPos position, WDist range)
	{
		return this.World.FindActorsInCircle(position, range)
			.Where(
				actor => !actor.IsDead
					&& actor.Owner != this.Player
					&& !actor.Owner.IsAlliedWith(this.Player)
					&& actor.TraitOrDefault<AttackBase>() != null
					&& (actor.Owner.NonCombatant ? this.Player.Shroud.IsExplored(actor.CenterPosition) : actor.CanBeViewedByPlayer(this.Player))
			)
			.Sum(actor => this.Cost(actor.Info));
	}

	public static int HealthPercent(Actor actor)
	{
		var health = actor.TraitOrDefault<IHealth>();

		return health == null || health.MaxHP == 0 ? 100 : health.HP * 100 / health.MaxHP;
	}
}
