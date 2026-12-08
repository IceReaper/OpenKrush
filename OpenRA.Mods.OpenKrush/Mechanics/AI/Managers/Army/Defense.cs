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

// Only the units needed against intruders leave their post, everything else carries on.
public sealed class Defense
{
	private readonly HashSet<Actor> defending = new();
	private readonly List<(WPos Position, int Tick)> threats = new();

	public bool Contains(Actor actor)
	{
		return this.defending.Contains(actor);
	}

	public void RespondToAttack(BotContext context, Actor self, AttackInfo e)
	{
		if (e.Attacker == null || e.Attacker.IsDead || e.Attacker.Owner.RelationshipWith(context.Player) != PlayerRelationship.Enemy)
			return;

		// Being hit reveals roughly where the attacker is, as the attacked unit's owner would notice.
		this.threats.Add((self.CenterPosition, context.World.WorldTick));
	}

	public void Tick(BotContext context, Actor[] garrisons, Actor[] bases)
	{
		this.threats.RemoveAll(threat => threat.Tick + context.Info.ThinkInterval * 4 < context.World.WorldTick);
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

		var candidates = garrisons.OrderBy(unit => Garrisons.ClosestBase(bases, unit) == attacked ? 0 : 1)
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
}
