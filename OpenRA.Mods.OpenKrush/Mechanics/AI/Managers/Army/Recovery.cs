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

using Docking.Orders;
using OpenRA.Traits;
using Veterancy.Traits;
using Role = BotRoles.Role;

// Pulls damaged units out of the fight before they die.
public sealed class Recovery
{
	private readonly HashSet<Actor> recovering = new();
	private readonly Dictionary<Actor, List<Actor>> repairQueues = new();

	public bool Contains(Actor actor)
	{
		return this.recovering.Contains(actor);
	}

	// Damaged vehicles go to a repair bay. Irreplaceable units and veterans leave earlier; veteran infantry heals
	// by standing still in front of the base. Units which would not heal there keep fighting. With money to spare,
	// ordinary units are cheaper to replace than to wait for. A repair bay serves a limited queue, as everything
	// waiting crowds its entrance: veterans take the place of ordinary units, only irreplaceable units always fit.
	public void Tick(BotContext context, Actor[] units, Actor[] bases)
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
				context.Move(unit, Garrisons.Home(context, bases, unit));
			else
				continue;

			this.recovering.Add(unit);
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
					context.Move(unit, Garrisons.Home(context, bases, unit));
			}
		}
	}
}
