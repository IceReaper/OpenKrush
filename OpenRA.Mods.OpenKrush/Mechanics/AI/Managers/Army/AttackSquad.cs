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

namespace OpenRA.Mods.OpenKrush.Mechanics.AI.Managers.Army;

using Common.Traits;
using OpenRA.Traits;
using Role = BotRoles.Role;

// The strong units of all garrisons together form the attack: they meet in front of the main base first, then
// strike as one. Weak units stay home unless they are needed, see WantsToAttack.
public sealed class AttackSquad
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

	private readonly SparedHeadquarters spared;
	private readonly List<Actor> squad = new();
	private readonly Queue<WPos> route = new();
	private AttackPhase phase;
	private int phaseStarted;
	private int squadValue;
	private int lastAttack;
	private int? requiredStrength;
	private WPos? goal;
	private bool clearing;
	private WPos? squadTarget;
	private Actor? focus;

	public AttackSquad(SparedHeadquarters spared)
	{
		this.spared = spared;
	}

	// What allied bots see of this one's attack: where it goes and what it brings.
	public WPos? AttackGoal => this.squad.Count > 0 ? this.goal : null;

	public int AttackValue => this.squad.Count > 0 ? this.squadValue : 0;

	public bool Contains(Actor actor)
	{
		return this.squad.Contains(actor);
	}

	public void Prune(BotContext context)
	{
		this.requiredStrength ??= context.Info.AttackStrength;
		this.squad.RemoveAll(actor => actor.IsDead || !actor.IsInWorld);
	}

	// Units leave the squad to recover, see Recovery.
	public void Release(Func<Actor, bool> leaving)
	{
		this.squad.RemoveAll(actor => leaving(actor));
	}

	public void Tick(BotContext context, Actor[] garrisons, Actor[] bases)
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

			var staging = Garrisons.Rally(context, bases.MinBy(actor => actor.ActorID));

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
		var confidence = Confidence.Percent(context, this.lastAttack);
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

	// Waypoints along the path of least resistance, see ThreatMap.Threat, up to where the goal's own defenses begin:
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

	// The attacking squad focuses its fire: the most valuable armed enemy units first, as they hurt the most. Then it
	// clears the target area: defenses, superweapons, the rest, the headquarters possibly spared for saboteurs.
	private bool FocusFire(BotContext context, WPos center)
	{
		var range = WDist.FromCells(12).LengthSquared;
		var spared = this.spared.Predicate(context);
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
			context.Move(unit, Garrisons.Home(context, bases, unit));

		if (!retreat)
			return;

		// The next attack needs to be stronger than the one which was beaten back.
		this.requiredStrength = Math.Min(
			this.requiredStrength!.Value * (100 + context.Info.AttackStrengthGrowth) / 100,
			context.Info.MaximumAttackStrength
		);
	}
}
