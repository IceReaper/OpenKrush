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
using OpenRA.Traits;

// Fires every charged support power at the most valuable spot of the enemy the bot knows of: buildings it saw,
// even under fog, and the units it sees right now. Spots near own or allied actors are spared.
public class SuperweaponManager : IBotManager
{
	public void Tick(BotContext context)
	{
		var manager = context.Player.PlayerActor.TraitOrDefault<SupportPowerManager>();

		if (manager == null)
			return;

		foreach (var power in manager.Powers.Values.Where(power => power.Ready && !power.Disabled))
		{
			var target = SuperweaponManager.FindTarget(context);

			if (target == null)
				return;

			// No direction picked: the power chooses one itself.
			context.Bot.QueueOrder(
				new(power.Key, manager.Self, Target.FromPos(target.Value), false) { SuppressVisualFeedback = true, ExtraData = uint.MaxValue }
			);
		}
	}

	private static WPos? FindTarget(BotContext context)
	{
		var spots = context.VisibleEnemies.Select(actor => (actor.CenterPosition, Value: context.Cost(actor.Info)))
			.Concat(context.RememberedEnemyBuildings.Select(frozen => (frozen.CenterPosition, Value: context.Cost(frozen.Info))))
			.ToArray();

		var friends = context.World.Actors.Where(
				actor => actor.IsInWorld && !actor.IsDead && actor.Owner.IsAlliedWith(context.Player) && context.Roles.IsAny(actor.Info, BotRoles.Role.Combat | BotRoles.Role.Building)
			)
			.Select(actor => actor.CenterPosition)
			.ToArray();

		var radius = WDist.FromCells(3).LengthSquared;

		return spots.Where(spot => friends.All(friend => (friend - spot.CenterPosition).HorizontalLengthSquared > radius * 4))
			.Select(spot => (spot.CenterPosition, Value: spots.Where(other => (other.CenterPosition - spot.CenterPosition).HorizontalLengthSquared <= radius).Sum(other => other.Value)))
			.Where(spot => spot.Value >= 500)
			.Select(spot => ((WPos, int)?)spot)
			.MaxByOrDefault(spot => spot!.Value.Item2)?.Item1;
	}
}
