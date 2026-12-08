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

using Bunkers.LobbyOptions;
using Bunkers.Traits;
using Common.Traits;
using Docking.Orders;
using Oil.Traits;
using OpenRA.Traits;
using Saboteurs.LobbyOptions;
using Saboteurs.Traits;
using Veterancy.Traits;
using Role = BotRoles.Role;

// Every base keeps its own garrison waiting in front of it. Garrisons defend their base, guard tech bunkers and
// only join up for an attack, which is made of the strong unit types. Irreplaceable units and veterans are pulled
// out before they die.
public class ArmyManager : IBotManager
{
	private enum AttackPhase
	{
		Staging,
		Attacking
	}

	private enum Attacking
	{
		No,
		Strong,
		Everyone
	}

	private readonly List<Actor> squad = new();
	private readonly Dictionary<Actor, List<Actor>> bunkerGuards = new();
	private readonly Dictionary<Actor, List<Actor>> escorts = new();
	private readonly HashSet<Actor> finishedBunkers = new();
	private readonly Dictionary<Actor, int> bunkerWaitSince = new();
	private readonly HashSet<Actor> attackedBunkers = new();
	private readonly HashSet<Actor> recovering = new();
	private readonly Dictionary<Actor, List<Actor>> repairQueues = new();
	private readonly HashSet<Actor> defending = new();
	private readonly Dictionary<Actor, Actor> posts = new();
	private readonly Dictionary<Actor, int> headquartersSpared = new();
	private readonly List<(WPos Position, int Tick)> threats = new();
	private AttackPhase phase;
	private int phaseStarted;
	private int squadValue;
	private int lastAttack;
	private int? requiredStrength;
	private WPos? goal;
	private readonly Queue<WPos> route = new();
	private bool clearing;
	private WPos? squadTarget;
	private Actor? focus;
	private Actor? scout;
	private CPos? scoutTarget;
	private bool scoutingDone;

	// Scout targets which turned out unreachable, like cells at the map edge or across water.
	private readonly HashSet<CPos> unreachable = new();

	// What allied bots see of this one's attack: where it goes and what it brings.
	public WPos? AttackGoal => this.squad.Count > 0 ? this.goal : null;

	public int AttackValue => this.squad.Count > 0 ? this.squadValue : 0;

	public void RespondToAttack(BotContext context, Actor self, AttackInfo e)
	{
		if (e.Attacker == null || e.Attacker.IsDead || e.Attacker.Owner.RelationshipWith(context.Player) != PlayerRelationship.Enemy)
			return;

		// Being hit reveals roughly where the attacker is, as the attacked unit's owner would notice.
		this.threats.Add((self.CenterPosition, context.World.WorldTick));
	}

	public void Tick(BotContext context)
	{
		this.requiredStrength ??= context.Info.AttackStrength;
		this.threats.RemoveAll(threat => threat.Tick + context.Info.ThinkInterval * 4 < context.World.WorldTick);
		this.squad.RemoveAll(actor => actor.IsDead || !actor.IsInWorld);

		var bases = context.OwnWith(Role.BaseCenter | Role.Building).ToArray();
		var units = context.OwnWith(Role.Combat).Where(actor => !context.Reserved.Contains(actor)).ToArray();

		this.Recover(context, units, bases);

		units = units.Where(actor => !this.recovering.Contains(actor)).ToArray();

		this.Scout(context, units);
		units = units.Where(actor => actor != this.scout).ToArray();

		this.Crush(context, units);
		this.ShootBuildings(context, units);

		var garrisons = units.Where(actor => !this.squad.Contains(actor)).ToArray();

		// Only the units needed against intruders leave their post, everything else carries on.
		this.Defend(context, garrisons, bases);
		garrisons = garrisons.Where(actor => !this.defending.Contains(actor)).ToArray();

		this.GuardBunkers(context, garrisons, bases);
		garrisons = garrisons.Where(actor => !this.bunkerGuards.Values.Any(guards => guards.Contains(actor))).ToArray();

		this.Escort(context, garrisons, bases);
		garrisons = garrisons.Where(actor => !this.escorts.Values.Any(escort => escort.Contains(actor))).ToArray();

		this.Gather(context, garrisons, bases);
		this.Attack(context, garrisons, bases);
	}

	// Damaged vehicles go to a repair bay. Irreplaceable units and veterans leave earlier; veteran infantry heals
	// by standing still in front of the base. Units which would not heal there keep fighting. With money to spare,
	// ordinary units are cheaper to replace than to wait for. A repair bay serves a limited queue, as everything
	// waiting crowds its entrance: veterans take the place of ordinary units, only irreplaceable units always fit.
	private void Recover(BotContext context, Actor[] units, Actor[] bases)
	{
		this.recovering.RemoveWhere(actor => actor.IsDead || !actor.IsInWorld || actor.Owner != context.Player || BotContext.HealthPercent(actor) >= 100);

		foreach (var bay in this.repairQueues.Keys.Where(bay => bay.IsDead || !bay.IsInWorld || bay.Owner != context.Player).ToArray())
		{
			foreach (var unit in this.repairQueues[bay])
				this.recovering.Remove(unit);

			this.repairQueues.Remove(bay);
		}

		foreach (var queue in this.repairQueues.Values)
			queue.RemoveAll(unit => !this.recovering.Contains(unit));

		// Being pushed around or attacked while waiting drops the order to dock.
		foreach (var (bay, queue) in this.repairQueues)
		{
			foreach (var unit in queue.Where(unit => unit.IsIdle))
				context.Order(DockOrderTargeter.Id, unit, Target.FromActor(bay));
		}

		var bays = context.OwnWith(Role.RepairBay).ToArray();

		int Queued(Actor bay)
		{
			return this.repairQueues.TryGetValue(bay, out var queue) ? queue.Count(unit => !context.IsIrreplaceable(unit)) : 0;
		}

		bool Fits(Actor bay, Actor unit)
		{
			return context.IsIrreplaceable(unit)
				|| Queued(bay) < context.Info.RepairQueuePerBay
				|| (context.IsPrecious(unit) && this.repairQueues.TryGetValue(bay, out var queue) && queue.Any(queued => !context.IsPrecious(queued)));
		}

		// Precious units are served first.
		foreach (var unit in units.Where(actor => !this.recovering.Contains(actor)).OrderByDescending(context.IsPrecious))
		{
			var precious = context.IsPrecious(unit);
			var threshold = precious ? context.Info.PreciousRepairHealthPercent : context.Info.RepairHealthPercent;

			if (BotContext.HealthPercent(unit) >= threshold || (!precious && context.Rich))
				continue;

			var heals = unit.Info.TraitInfoOrDefault<VeterancyInfo>()?.HealRates.Length > 0 && unit.Trait<Veterancy>().Level > 0;

			if (context.Roles.Is(unit.Info, Role.Repairable) && bays.Length > 0)
			{
				var bay = bays.Where(candidate => Fits(candidate, unit))
					.MinByOrDefault(candidate => (candidate.Location - unit.Location).LengthSquared);

				if (bay == null)
					continue;

				if (!this.repairQueues.TryGetValue(bay, out var queue))
					this.repairQueues[bay] = queue = new();

				queue.Add(unit);
				context.Order(DockOrderTargeter.Id, unit, Target.FromActor(bay));
			}
			else if (heals && bases.Length > 0)
				context.Move(unit, this.Rally(context, ArmyManager.ClosestBase(bases, unit)));
			else
				continue;

			this.recovering.Add(unit);
			this.squad.Remove(unit);
		}

		// Over the limit, the last ordinary units in the queue give up their place, then the last veterans.
		foreach (var (bay, queue) in this.repairQueues)
		{
			var limited = queue.Where(unit => !context.IsIrreplaceable(unit)).OrderByDescending(context.IsPrecious).ToList();

			foreach (var unit in limited.Skip(context.Info.RepairQueuePerBay))
			{
				queue.Remove(unit);
				this.recovering.Remove(unit);

				if (bases.Length > 0)
					context.Move(unit, this.Rally(context, ArmyManager.ClosestBase(bases, unit)));
			}
		}
	}

	// One fast, cheap unit explores the map: once seen, tech bunkers, oil and neutral buildings stay known. With
	// everything explored, it becomes part of the army again.
	private void Scout(BotContext context, Actor[] units)
	{
		if (this.scoutingDone)
			return;

		// Once every enemy, tech bunker and oil patch is found, there is nothing left worth scouting for. How many
		// there are is part of the game setup.
		var shroud = context.Player.Shroud;
		var enemiesFound = context.World.Players
			.Where(player => !player.NonCombatant && player.WinState == WinState.Undefined && player.RelationshipWith(context.Player) == PlayerRelationship.Enemy)
			.All(player => context.Intel.RememberedEnemyBuildings.Any(frozen => frozen.Owner == player));

		if (enemiesFound
			&& context.World.ActorsHavingTrait<OilPatch>().All(actor => actor.IsDead || shroud.IsExplored(actor.CenterPosition))
			&& context.World.ActorsHavingTrait<TechBunker>().All(actor => actor.IsDead || shroud.IsExplored(actor.CenterPosition)))
		{
			this.scoutingDone = true;
			this.scout = null;

			return;
		}

		if (this.scout is { IsDead: false, IsInWorld: true } && this.scout.Owner == context.Player)
		{
			if (this.scoutTarget != null && !shroud.IsExplored(this.scoutTarget.Value))
			{
				if (!this.scout.IsIdle)
					return;

				// Standing idle short of the target: the way there does not exist.
				this.unreachable.Add(this.scoutTarget.Value);
			}
		}
		else
		{
			this.scout = units.Where(actor => actor.IsIdle && !context.IsPrecious(actor) && actor.Info.HasTraitInfo<MobileInfo>())
				.OrderByDescending(actor => actor.Info.TraitInfo<MobileInfo>().Speed)
				.ThenBy(actor => context.Cost(actor.Info))
				.FirstOrDefault();

			if (this.scout == null)
				return;
		}

		var map = context.World.Map;
		var enemies = context.Intel.RememberedEnemyBuildings.Select(frozen => map.CellContaining(frozen.CenterPosition)).ToArray();
		var avoid = context.Info.DefenseRadius * context.Info.DefenseRadius;
		var from = this.scout.Location;

		// A coarse grid is enough: the scout reveals everything around its way.
		this.scoutTarget = map.AllCells.Where(cell => cell.X % 8 == 4 && cell.Y % 8 == 4)
			.Where(cell => map.Contains(cell) && !shroud.IsExplored(cell) && !this.unreachable.Contains(cell))
			.Where(cell => enemies.All(enemy => (enemy - cell).LengthSquared > avoid))
			.Select(cell => (CPos?)cell)
			.MinByOrDefault(cell => (cell!.Value - from).LengthSquared);

		if (this.scoutTarget == null)
		{
			this.scout = null;

			return;
		}

		context.Move(this.scout, map.CenterOfCell(this.scoutTarget.Value));
	}

	// Vehicles able to crush infantry run over the enemy infantry close by: cheaper than shooting it.
	private void Crush(BotContext context, Actor[] units)
	{
		var range = WDist.FromCells(context.Info.CrushRange).LengthSquared;
		var locomotors = context.World.WorldActor.TraitsImplementing<Locomotor>().ToDictionary(locomotor => locomotor.Info.Name, locomotor => locomotor.Info.Crushes);

		var victims = context.Intel.VisibleEnemies.Where(actor => actor.TraitsImplementing<ICrushable>().Any()).ToArray();

		if (victims.Length == 0)
			return;

		var taken = new HashSet<Actor>();

		foreach (var unit in units)
		{
			if (unit.Info.TraitInfoOrDefault<MobileInfo>() is not { } mobile || !locomotors.TryGetValue(mobile.Locomotor, out var crushes) || crushes.IsEmpty)
				continue;

			var victim = victims.Where(victim => !taken.Contains(victim) && (victim.CenterPosition - unit.CenterPosition).HorizontalLengthSquared <= range)
				.Where(victim => victim.TraitsImplementing<ICrushable>().Any(crushable => crushable.CrushableBy(victim, unit, crushes)))
				.MinByOrDefault(actor => (actor.CenterPosition - unit.CenterPosition).HorizontalLengthSquared);

			if (victim == null)
				continue;

			taken.Add(victim);
			context.Move(unit, victim.CenterPosition);
		}
	}

	private static Actor ClosestBase(Actor[] bases, Actor unit)
	{
		return bases.MinBy(actor => (actor.Location - unit.Location).LengthSquared);
	}

	private void Defend(BotContext context, Actor[] garrisons, Actor[] bases)
	{
		this.defending.RemoveWhere(actor => actor.IsDead || !actor.IsInWorld);

		var radius = WDist.FromCells(context.Info.DefenseRadius).LengthSquared;
		var buildings = context.OwnWith(Role.Building).Select(actor => actor.CenterPosition).ToArray();

		bool InBase(WPos position)
		{
			return buildings.Any(building => (building - position).HorizontalLengthSquared <= radius);
		}

		// Aircraft over the base cannot be chased by ground units; towers deal with them.
		var intruders = context.Intel.VisibleEnemies.Where(actor => context.Roles.IsAny(actor.Info, Role.Combat | Role.Saboteur) && !context.Roles.Is(actor.Info, Role.Aircraft))
			.Where(actor => InBase(actor.CenterPosition))
			.ToArray();

		var intruder = intruders.Select(actor => (WPos?)actor.CenterPosition).FirstOrDefault()
			?? this.threats.Where(threat => InBase(threat.Position)).Select(threat => (WPos?)threat.Position).FirstOrDefault();

		// Without trouble at home, the garrisons help allies whose bases are attacked.
		if (intruder == null)
		{
			var allied = context.World.ActorsHavingTrait<Building>()
				.Where(actor => actor.Owner != context.Player && actor.Owner.IsAlliedWith(context.Player))
				.Select(actor => actor.CenterPosition)
				.ToArray();

			intruders = context.Intel.VisibleEnemies.Where(actor => context.Roles.IsAny(actor.Info, Role.Combat | Role.Saboteur) && !context.Roles.Is(actor.Info, Role.Aircraft))
				.Where(actor => allied.Any(building => (building - actor.CenterPosition).HorizontalLengthSquared <= radius))
				.ToArray();

			intruder = intruders.Select(actor => (WPos?)actor.CenterPosition).FirstOrDefault();
		}

		if (intruder == null || bases.Length == 0)
		{
			this.defending.Clear();

			return;
		}

		// The attacked base's garrison answers with about twice the intruders' value, nearest first. When that is
		// not enough, the other garrisons help.
		var threat = Math.Max(intruders.Sum(actor => context.Cost(actor.Info)), 500) * 2;
		var attacked = bases.MinBy(actor => (actor.CenterPosition - intruder.Value).HorizontalLengthSquared);

		var candidates = garrisons.OrderBy(unit => ArmyManager.ClosestBase(bases, unit) == attacked ? 0 : 1)
			.ThenBy(unit => (unit.CenterPosition - intruder.Value).HorizontalLengthSquared);

		var value = this.defending.Sum(actor => context.Cost(actor.Info));

		foreach (var unit in candidates.Where(actor => !this.defending.Contains(actor)))
		{
			if (value >= threat)
				break;

			this.defending.Add(unit);
			value += context.Cost(unit.Info);
		}

		foreach (var unit in this.defending.Where(actor => actor.IsIdle))
			context.AttackMove(unit, intruder.Value);
	}

	// Bunker units are strong: the bot keeps a guard at every known bunker near its bases, so the bunker opens for
	// the bot (by proximity, or by a technician the guard protects) and not for the enemy. Bunkers which open only
	// once are released after they were seen open; others re-lock and get guarded on.
	// Like a player, the bot goes for a bunker only when confident to beat what defends it, like neutral towers next to
	// it, see Confidence. Once it goes for it, the guards stay until they won or are gone.
	private void GuardBunkers(BotContext context, Actor[] available, Actor[] bases)
	{
		var uses = context.World.WorldActor.TraitOrDefault<TechBunkerUses>()?.Uses ?? TechBunkerUsesInfo.Default;
		var range = context.Info.BunkerGuardRange * context.Info.BunkerGuardRange;
		var locations = bases.Select(actor => actor.Location).ToArray();

		foreach (var bunker in context.Intel.KnownNeutralBuildings.Where(actor => actor.TraitOrDefault<TechBunker>() != null))
		{
			if (uses == TechBunkerUsesType.Once
				&& bunker.CanBeViewedByPlayer(context.Player)
				&& bunker.Trait<TechBunker>().State is TechBunkerState.Opening or TechBunkerState.Opened)
				this.finishedBunkers.Add(bunker);
		}

		var bunkers = context.Intel.KnownNeutralBuildings.Where(actor => actor.TraitOrDefault<TechBunker>() != null && !this.finishedBunkers.Contains(actor))
			.Where(actor => locations.Any(location => (location - actor.Location).LengthSquared <= range))
			.OrderBy(actor => locations.Min(location => (location - actor.Location).LengthSquared))
			.ToArray();

		foreach (var bunker in this.bunkerGuards.Keys.Where(bunker => !bunkers.Contains(bunker)).ToArray())
		{
			this.bunkerGuards.Remove(bunker);
			this.bunkerWaitSince.Remove(bunker);
			this.attackedBunkers.Remove(bunker);
		}

		context.SecuredBunkers.RemoveWhere(bunker => !bunkers.Contains(bunker));

		// Weak units are good enough to stand guard.
		var free = available.Where(actor => !this.bunkerGuards.Values.Any(guards => guards.Contains(actor)) && !context.Roles.Is(actor.Info, Role.Aircraft))
			.OrderByDescending(context.IsWeak)
			.ToList();

		var spot = WDist.FromCells(2).LengthSquared;

		foreach (var bunker in bunkers)
		{
			if (!this.bunkerGuards.TryGetValue(bunker, out var guards))
				this.bunkerGuards[bunker] = guards = new();

			guards.RemoveAll(actor => actor.IsDead || !actor.IsInWorld || this.recovering.Contains(actor) || actor.Owner != context.Player);

			if (guards.Count == 0)
				this.attackedBunkers.Remove(bunker);

			var threat = context.Intel.HostileStrengthNear(bunker.CenterPosition, WDist.FromCells(context.Info.BunkerThreatRange));
			var required = Math.Max(context.Info.BunkerGuardStrength, threat * context.Info.Confidence / 100);

			if (threat == 0)
			{
				context.SecuredBunkers.Add(bunker);
				this.attackedBunkers.Remove(bunker);
				this.bunkerWaitSince.Remove(bunker);
			}
			else
			{
				context.SecuredBunkers.Remove(bunker);

				// Against defenses, the strong units go first.
				free = free.OrderBy(context.IsWeak).ToList();

				if (!this.attackedBunkers.Contains(bunker))
				{
					if (!this.bunkerWaitSince.TryGetValue(bunker, out var since))
						this.bunkerWaitSince[bunker] = since = context.World.WorldTick;

					var wanted = Math.Max(context.Info.BunkerGuardStrength, threat * ArmyManager.Confidence(context, since) / 100);

					if (guards.Concat(free).Sum(actor => context.Cost(actor.Info)) < wanted)
					{
						free.AddRange(guards);
						guards.Clear();

						continue;
					}

					this.attackedBunkers.Add(bunker);
					this.bunkerWaitSince[bunker] = context.World.WorldTick;
				}
			}

			while (guards.Sum(actor => context.Cost(actor.Info)) < required && free.Count > 0)
			{
				var guard = free[0];
				free.RemoveAt(0);
				guards.Add(guard);
			}

			foreach (var guard in guards.Where(actor => actor.IsIdle && (actor.CenterPosition - bunker.CenterPosition).HorizontalLengthSquared > spot))
				context.AttackMove(guard, bunker.CenterPosition);
		}
	}

	// In front of a base towards the enemy, beyond its outermost building and away from oil, so tankers and
	// construction are never blocked by waiting units.
	// Mobile bases and derricks are unarmed and expensive: on their way outside the bases, a few units go along until
	// they deployed. Back in reach of the base defenses, or standing idle, they need no escort.
	private void Escort(BotContext context, Actor[] available, Actor[] bases)
	{
		var radius = WDist.FromCells(context.Info.DefenseRadius).LengthSquared;

		bool Travels(Actor actor)
		{
			return !actor.IsDead && actor.IsInWorld && !actor.IsIdle
				&& bases.All(building => (building.CenterPosition - actor.CenterPosition).HorizontalLengthSquared > radius);
		}

		foreach (var traveler in this.escorts.Keys.Where(actor => !Travels(actor)).ToArray())
			this.escorts.Remove(traveler);

		var free = available.Where(actor => !this.escorts.Values.Any(escort => escort.Contains(actor))).ToList();
		// The escort keeps its distance: a derrick deploys only standing exactly on its patch, and OilManager shoves
		// idle units off the cells around the patch.
		var distance = WDist.FromCells(4).Length;
		var near = WDist.FromCells(6).LengthSquared;

		foreach (var traveler in context.OwnWith(Role.MobileBase).Concat(context.OwnWith(Role.Derrick)).Where(Travels))
		{
			if (!this.escorts.TryGetValue(traveler, out var escort))
				this.escorts[traveler] = escort = new();

			escort.RemoveAll(actor => actor.IsDead || !actor.IsInWorld);

			while (free.Count > 0 && escort.Sum(actor => context.Cost(actor.Info)) < context.Info.EscortStrength)
			{
				var closest = free.MinBy(actor => (actor.CenterPosition - traveler.CenterPosition).HorizontalLengthSquared)!;
				free.Remove(closest);
				escort.Add(closest);
			}

			foreach (var actor in escort.Where(actor => (actor.CenterPosition - traveler.CenterPosition).HorizontalLengthSquared > near))
			{
				var offset = actor.CenterPosition - traveler.CenterPosition;
				context.Move(actor, traveler.CenterPosition + offset * distance / Math.Max(offset.HorizontalLength, 1));
			}
		}
	}

	private WPos Rally(BotContext context, Actor baseCenter)
	{
		var center = baseCenter.CenterPosition;
		var enemy = context.Intel.EnemyTargets(center).FirstOrDefault();

		if (enemy == WPos.Zero)
			return center;

		var direction = enemy - center;
		var radius = WDist.FromCells(context.Info.DefenseRadius).LengthSquared;
		var buildings = context.OwnWith(Role.Building).Select(actor => actor.CenterPosition).ToArray();
		var patches = context.Intel.KnownOilPatches.Select(patch => patch.CenterPosition).ToArray();
		var extent = buildings.Where(building => (building - center).HorizontalLengthSquared <= radius)
			.Select(building => (building - center).HorizontalLength)
			.DefaultIfEmpty(0)
			.Max() / 1024;

		var clearance = WDist.FromCells(4).LengthSquared;
		var oilClearance = WDist.FromCells(context.Info.OilReserveRadius).LengthSquared;
		var map = context.World.Map;

		for (var distance = extent + context.Info.RallyDistance; distance < extent + context.Info.RallyDistance * 3; distance++)
		{
			var rally = center + direction * distance * 1024 / Math.Max(direction.Length, 1);

			if (map.Contains(map.CellContaining(rally))
				&& buildings.All(building => (building - rally).HorizontalLengthSquared > clearance)
				&& patches.All(patch => (patch - rally).HorizontalLengthSquared > oilClearance))
				return rally;
		}

		return center + direction * (extent + context.Info.RallyDistance) * 1024 / Math.Max(direction.Length, 1);
	}

	private void Gather(BotContext context, Actor[] garrisons, Actor[] bases)
	{
		if (bases.Length == 0)
			return;

		var range = WDist.FromCells(4).LengthSquared;
		var rallies = bases.ToDictionary(actor => actor, actor => this.Rally(context, actor));

		// Every base gets its share of the garrison, also one far away like a conquered headquarters: otherwise
		// all units would stay at the base they came from. A unit keeps its post until it is needed elsewhere.
		foreach (var unit in this.posts.Keys.Where(unit => !garrisons.Contains(unit) || !bases.Contains(this.posts[unit])).ToArray())
			this.posts.Remove(unit);

		foreach (var unit in garrisons.Where(unit => !this.posts.ContainsKey(unit)))
			this.posts[unit] = ArmyManager.ClosestBase(bases, unit);

		var manned = bases.ToDictionary(actor => actor, actor => this.posts.Values.Count(post => post == actor));

		foreach (var unit in garrisons.Where(actor => actor.IsIdle))
		{
			var post = this.posts[unit];
			var emptiest = bases.MinBy(actor => manned[actor]);

			if (manned[post] > manned[emptiest] + 1)
			{
				manned[post]--;
				manned[emptiest]++;
				this.posts[unit] = post = emptiest;
			}

			var rally = rallies[post];

			if ((unit.CenterPosition - rally).HorizontalLengthSquared > range)
				context.AttackMove(unit, rally);
		}
	}

	// The strong units of all garrisons together form the attack: they meet in front of the main base first, then
	// strike as one. Weak units stay home unless they are needed, see WantsToAttack.
	private void Attack(BotContext context, Actor[] garrisons, Actor[] bases)
	{
		if (this.squad.Count == 0)
		{
			context.Approach = null;

			var everyone = garrisons.Where(actor => actor.IsIdle).ToArray();
			var idle = everyone.Where(actor => !context.IsWeak(actor)).ToArray();
			var value = idle.Sum(actor => context.Cost(actor.Info));

			if (bases.Length == 0 || everyone.Length == 0)
				return;

			var home = bases.MinBy(actor => actor.ActorID)!.CenterPosition;
			var attack = this.WantsToAttack(context, home, value, everyone.Sum(actor => context.Cost(actor.Info)));

			if (attack == Attacking.No)
				return;

			// Not confident with the strong units alone, the weak units come along too.
			if (attack == Attacking.Everyone)
			{
				idle = everyone;
				value = idle.Sum(actor => context.Cost(actor.Info));
			}

			if (idle.Length == 0)
				return;

			this.lastAttack = context.World.WorldTick;
			this.squad.AddRange(idle);
			this.squadValue = value;
			this.squadTarget = null;
			this.phase = AttackPhase.Staging;
			this.phaseStarted = context.World.WorldTick;

			var staging = this.Rally(context, bases.MinBy(actor => actor.ActorID));

			foreach (var unit in this.squad)
				context.AttackMove(unit, staging);

			return;
		}

		var remaining = this.squad.Sum(actor => context.Cost(actor.Info));

		if (remaining * 100 < this.squadValue * (100 - context.Info.AttackRetreatLosses))
		{
			this.Disband(context, true, bases);

			return;
		}

		var center = new WPos(
			(int)this.squad.Average(actor => (long)actor.CenterPosition.X),
			(int)this.squad.Average(actor => (long)actor.CenterPosition.Y),
			0
		);

		if (this.phase == AttackPhase.Staging)
		{
			// Start once most of the squad arrived, or after waiting long enough for stragglers.
			var near = WDist.FromCells(6).LengthSquared;
			var arrived = this.squad.Count(actor => (actor.CenterPosition - center).HorizontalLengthSquared <= near);

			if (arrived * 100 < this.squad.Count * 80 && context.World.WorldTick - this.phaseStarted < 25 * 60)
				return;

			this.phase = AttackPhase.Attacking;
			this.PlanRoute(context, this.goal);
		}

		var speed = this.squad.Select(actor => actor.Info.TraitInfoOrDefault<MobileInfo>()?.Speed ?? 0).Where(value => value > 0).DefaultIfEmpty(0).Min();
		context.Approach = this.goal != null && speed > 0 ? (center, this.goal.Value, speed) : null;

		if (this.FocusFire(context, center))
			return;

		// The way in leads along the waypoints, around the defenses the bot knows, to the least defended side.
		while (this.route.TryPeek(out var waypoint) && (waypoint - center).HorizontalLengthSquared <= WDist.FromCells(4).LengthSquared)
		{
			this.route.Dequeue();
			this.squadTarget = null;
		}

		if (this.route.TryPeek(out var next))
		{
			if (this.squadTarget == next && this.squad.Any(actor => !actor.IsIdle))
				return;

			this.squadTarget = next;

			foreach (var unit in this.squad)
				context.AttackMove(unit, next);

			return;
		}

		if (this.squadTarget != null && this.squad.Any(actor => !actor.IsIdle))
			return;

		// An oil field to expand to is cleared, not more: once no enemy is left there, the squad goes home.
		if (this.clearing && this.goal is { } field)
		{
			var cleared = context.Intel.HostileStrengthNear(field, WDist.FromCells(context.Info.DefenseRadius)) == 0
				&& !context.Intel.HasEnemyNear(field, context.Info.DefenseRadius);

			if (cleared)
			{
				this.Disband(context, false, bases);

				return;
			}

			this.squadTarget = field;

			foreach (var unit in this.squad)
				context.AttackMove(unit, field);

			return;
		}

		// The chosen target first, then whatever enemy building is closest.
		var target = this.goal != null && context.Intel.EnemyTargets(this.goal.Value).Any(position => (position - this.goal.Value).HorizontalLengthSquared <= WDist.FromCells(context.Info.DefenseRadius).LengthSquared)
			? this.goal
			: context.Intel.EnemyTargets(center).Select(position => (WPos?)position).FirstOrDefault();

		this.goal = target;

		if (target == null)
		{
			this.Disband(context, false, bases);

			return;
		}

		this.squadTarget = target;

		foreach (var unit in this.squad)
			context.AttackMove(unit, target.Value);
	}

	// Like a player, the bot attacks when confident to win, see Confidence: its units must be worth that share of what
	// it knows defends the target, and of the required attack strength, which stands in for what it does not know. It
	// picks the target it most likely beats, a superweapon if it can, else the weakest spot. When the strong units
	// alone are not enough, everyone goes.
	private Attacking WantsToAttack(BotContext context, WPos home, int value, int total)
	{
		var confidence = ArmyManager.Confidence(context, this.lastAttack);
		context.AirstrikeAlone = false;

		// An ally attacking already gets help at its goal: together they are stronger than each alone.
		var joined = context.AlliedArmies().Where(army => army.AttackGoal != null).MaxByOrDefault(army => army.AttackValue);

		if (joined != null && value > 0)
		{
			var goal = joined.AttackGoal!.Value;
			var needed = (long)Math.Max(this.requiredStrength!.Value, context.Intel.EnemyStrengthAt(goal) - context.ReadyAirstrikes) * confidence / 100;

			if (value + joined.AttackValue >= needed)
			{
				this.goal = goal;
				this.clearing = false;

				return Attacking.Strong;
			}
		}

		// An oil field enemies keep the bot from expanding to is fought for before enemy buildings of the same strength.
		var candidates = context.Intel.KnownEnemyTargets().Select(known => (known.Target, known.Strength, known.Important, Clearing: false));

		if (context.ContestedExpansion is { } contested)
			candidates = candidates.Append((contested.Position, contested.Strength, false, true));

		var target = candidates
			.OrderByDescending(known => known.Important && value * 100L >= known.Strength * confidence)
			.ThenByDescending(known => known.Clearing && value * 100L >= known.Strength * confidence)
			.ThenBy(known => known.Strength)
			.ThenBy(known => (known.Target - home).LengthSquared)
			.Select(known => ((WPos, int, bool)?)(known.Target, known.Strength, known.Clearing))
			.FirstOrDefault();

		this.goal = target?.Item1;
		this.clearing = target?.Item3 ?? false;

		// A ready airstrike hits the defense first: about its own value is taken off what the army has to beat.
		var strength = Math.Max(0, (target?.Item2 ?? 0) - context.ReadyAirstrikes);
		var required = Math.Max(this.requiredStrength!.Value, strength) * confidence / 100;

		// With money to spare, losses are replaced quickly: half the strength is enough to keep up the pressure, as
		// long as it still beats the enemy.
		if (value >= required || (context.Rich && value * 2 >= required && value >= strength * confidence / 100))
			return Attacking.Strong;

		if (total >= required)
			return Attacking.Everyone;

		// Ready airstrikes are not kept waiting for the army: with what they take off the enemy, a fair chance is
		// enough to attack now. Without any chance, they fly alone.
		if (context.ReadyAirstrikes > 0)
		{
			if (total > 0 && total >= Math.Max(this.requiredStrength!.Value * 2 / 3, strength))
				return Attacking.Everyone;

			context.AirstrikeAlone = true;
		}

		return Attacking.No;
	}

	// Waypoints along the path of least resistance, see BotContext.Threat, up to where the goal's own defenses begin:
	// the squad reaches the goal from its weakest side instead of fighting its way through everything in between.
	private void PlanRoute(BotContext context, WPos? goal)
	{
		this.route.Clear();

		var walker = this.squad.Where(actor => actor.Info.HasTraitInfo<MobileInfo>()).MinByOrDefault(actor => actor.Info.TraitInfo<MobileInfo>().Speed);

		if (goal == null || walker == null || context.Threats.SafePath(walker, goal.Value, WDist.Zero) is not { } way)
			return;

		var map = context.World.Map;
		var defended = WDist.FromCells(context.Info.DefenseRadius).LengthSquared;

		for (var i = 8; i < way.Path.Length; i += 8)
		{
			var position = map.CenterOfCell(way.Path[i]);

			if ((position - goal.Value).HorizontalLengthSquared <= defended)
				break;

			this.route.Enqueue(position);
		}
	}

	// The share of the known hostile strength, in percent, the bot wants to bring along. Right after an attack it wants
	// to be clearly stronger; waiting, it drops steadily, below even and on, so the bot does not dig in forever.
	private static long Confidence(BotContext context, int since)
	{
		var steps = (context.World.WorldTick - since) / Math.Max(context.Info.ConfidenceInterval, 1);

		return Math.Max(0, context.Info.Confidence - steps * context.Info.ConfidenceDecay);
	}

	private Func<Actor, bool> Spared(BotContext context)
	{
		var conquer = (context.World.WorldActor.TraitOrDefault<SaboteurUsage>()?.Usage ?? SaboteurUsageInfo.Default) == SaboteurUsageType.Conquer
			&& (context.OwnWith(Role.Saboteur).Any() || context.Production.Buildable(Role.Saboteur) != null);

		var ownHeadquarters = context.OwnWith(Role.BaseCenter | Role.Building).Select(actor => actor.CenterPosition).ToArray();
		var nearby = WDist.FromCells(context.Info.OilClaimRange).LengthSquared;

		foreach (var spared in this.headquartersSpared.Keys.Where(actor => actor.IsDead || !actor.IsInWorld || actor.Owner == context.Player).ToArray())
			this.headquartersSpared.Remove(spared);

		return building =>
		{
			if (!conquer || !context.Roles.Is(building.Info, Role.BaseCenter) || building.TraitOrDefault<SaboteurConquerable>() is not { IsTraitDisabled: false })
				return false;

			if (ownHeadquarters.Any(position => (position - building.CenterPosition).HorizontalLengthSquared <= nearby))
				return false;

			if (!this.headquartersSpared.TryGetValue(building, out var since))
				this.headquartersSpared[building] = since = context.World.WorldTick;

			return context.World.WorldTick - since < context.Info.ConquerTimeout;
		};
	}

	// Units only attack buildings when ordered to: idle ones shoot at what stands next to them instead of waiting
	// there, defenses first.
	private void ShootBuildings(BotContext context, Actor[] units)
	{
		var buildings = context.Intel.VisibleEnemies.Where(actor => context.Roles.Is(actor.Info, Role.Building)).ToArray();

		if (buildings.Length == 0)
			return;

		var spared = this.Spared(context);
		buildings = buildings.Where(building => !spared(building)).ToArray();

		foreach (var unit in units.Where(actor => actor.IsIdle))
		{
			var reach = unit.TraitsImplementing<Armament>().Select(armament => armament.MaxRange().Length).DefaultIfEmpty(0).Max();

			if (reach == 0)
				continue;

			var range = (long)(reach + 1024) * (reach + 1024);

			var building = buildings.Where(actor => (actor.CenterPosition - unit.CenterPosition).HorizontalLengthSquared <= range)
				.OrderByDescending(actor => context.Roles.Is(actor.Info, Role.Defense))
				.ThenBy(actor => (actor.CenterPosition - unit.CenterPosition).HorizontalLengthSquared)
				.FirstOrDefault();

			if (building != null)
				context.Order("Attack", unit, Target.FromActor(building));
		}
	}

	// The attacking squad focuses its fire: the most valuable armed enemy units first, as they hurt the most. Then it
	// clears the target area: defenses, superweapons, the rest, the headquarters possibly spared for saboteurs.
	private bool FocusFire(BotContext context, WPos center)
	{
		var range = WDist.FromCells(12).LengthSquared;
		var spared = this.Spared(context);
		var near = context.Intel.VisibleEnemies.Where(actor => (actor.CenterPosition - center).HorizontalLengthSquared <= range).ToArray();

		var building = near.Where(actor => !context.Roles.Is(actor.Info, Role.Building) && actor.Info.HasTraitInfo<AttackBaseInfo>())
				.MaxByOrDefault(actor => context.Cost(actor.Info))
			?? near.Where(actor => context.Roles.Is(actor.Info, Role.Building))
				.Where(actor => !spared(actor))
				.OrderByDescending(actor => context.Roles.Is(actor.Info, Role.Defense))
				.ThenByDescending(actor => context.Roles.Is(actor.Info, Role.Superweapon))
				.ThenBy(actor => (actor.CenterPosition - center).HorizontalLengthSquared)
				.FirstOrDefault();

		if (building == null)
			return false;

		// A new focus redirects the whole squad. Otherwise only idle units are sent, as busy ones are already
		// shooting at it or fighting off defenders.
		var refocus = building != this.focus;
		this.focus = building;

		foreach (var unit in this.squad.Where(actor => refocus || actor.IsIdle))
			context.Order("Attack", unit, Target.FromActor(building));

		this.squadTarget = null;

		return true;
	}

	private void Disband(BotContext context, bool retreat, Actor[] bases)
	{
		var units = this.squad.ToArray();
		this.squad.Clear();
		this.squadTarget = null;
		this.focus = null;
		this.goal = null;
		this.clearing = false;
		this.route.Clear();
		context.Approach = null;

		if (bases.Length == 0)
			return;

		foreach (var unit in units)
			context.Move(unit, this.Rally(context, ArmyManager.ClosestBase(bases, unit)));

		if (!retreat)
			return;

		// The next attack needs to be stronger than the one which was beaten back.
		this.requiredStrength = Math.Min(
			this.requiredStrength!.Value * (100 + context.Info.AttackStrengthGrowth) / 100,
			context.Info.MaximumAttackStrength
		);
	}
}
