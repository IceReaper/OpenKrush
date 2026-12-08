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

// What units do on their own initiative, whatever task they have.
public static class Habits
{
	// Vehicles able to crush infantry run over the enemy infantry close by: cheaper than shooting it.
	public static void Crush(BotContext context, Actor[] units)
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

	// Units only attack buildings when ordered to: idle ones shoot at what stands next to them instead of waiting
	// there, defenses first.
	public static void ShootBuildings(BotContext context, Actor[] units, SparedHeadquarters spared)
	{
		var buildings = context.Intel.VisibleEnemies.Where(actor => context.Roles.Is(actor.Info, Role.Building)).ToArray();

		if (buildings.Length == 0)
			return;

		var isSpared = spared.Predicate(context);
		buildings = buildings.Where(building => !isSpared(building)).ToArray();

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
}
