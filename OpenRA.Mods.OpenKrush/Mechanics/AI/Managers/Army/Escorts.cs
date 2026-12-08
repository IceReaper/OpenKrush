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

using Role = BotRoles.Role;

// Mobile bases and derricks are unarmed and expensive: on their way outside the bases, a few units go along until
// they deployed. Back in reach of the base defenses, or standing idle, they need no escort.
public sealed class Escorts
{
	private readonly Dictionary<Actor, List<Actor>> escorts = new();

	public bool Contains(Actor actor)
	{
		return this.escorts.Values.Any(escort => escort.Contains(actor));
	}

	public void Tick(BotContext context, Actor[] available, Actor[] bases)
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
}
