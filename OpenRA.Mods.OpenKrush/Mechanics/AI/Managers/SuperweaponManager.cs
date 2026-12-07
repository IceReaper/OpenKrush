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
// Airstrikes are tactical: they wait for an attack and hit the defense the army runs into shortly before it arrives,
// so it breaks through right there. Without an attack for long, they are fired like any other power.
public class SuperweaponManager : IBotManager
{
	private readonly Dictionary<string, int> readySince = new();

	public void Tick(BotContext context)
	{
		var manager = context.Player.PlayerActor.TraitOrDefault<SupportPowerManager>();

		if (manager == null)
			return;

		foreach (var power in manager.Powers.Values.Where(power => power.Ready && !power.Disabled))
		{
			if (power.Info is AirstrikePowerInfo airstrike && power.Instances.FirstOrDefault()?.Self is { IsInWorld: true } airfield)
			{
				var since = this.readySince.TryGetValue(power.Key, out var tick) ? tick : this.readySince[power.Key] = context.World.WorldTick;

				if (context.World.WorldTick - since < context.Info.AirstrikePatience)
				{
					var strike = SuperweaponManager.TimedStrike(context, airstrike, airfield);

					if (strike == null)
						continue;

					this.readySince.Remove(power.Key);
					context.Bot.QueueOrder(new(power.Key, manager.Self, Target.FromPos(strike.Value), false) { SuppressVisualFeedback = true, ExtraData = uint.MaxValue });

					continue;
				}
			}

			this.readySince.Remove(power.Key);

			var target = SuperweaponManager.FindTarget(context);

			if (target == null)
				return;

			// No direction picked: the power chooses one itself.
			context.Bot.QueueOrder(
				new(power.Key, manager.Self, Target.FromPos(target.Value), false) { SuppressVisualFeedback = true, ExtraData = uint.MaxValue }
			);
		}
	}

	// The enemy defense closest to the approaching army near its goal, once the bombers would arrive AirstrikeLead before
	// the army does. Airstrikes fly in from beyond the map edge behind their airfield, see AdvancedAirstrikePower.
	private static WPos? TimedStrike(BotContext context, AirstrikePowerInfo airstrike, Actor airfield)
	{
		if (context.Approach is not { } approach)
			return null;

		var range = WDist.FromCells(context.Info.DefenseRadius).LengthSquared;

		var defense = context.VisibleEnemies.Where(actor => actor.Info.HasTraitInfo<AttackBaseInfo>()).Select(actor => actor.CenterPosition)
			.Concat(context.RememberedEnemyBuildings.Where(frozen => frozen.Info.HasTraitInfo<AttackBaseInfo>()).Select(frozen => frozen.CenterPosition))
			.Where(position => (position - approach.Goal).HorizontalLengthSquared <= range)
			.Select(position => (WPos?)position)
			.MinByOrDefault(position => (position!.Value - approach.From).HorizontalLengthSquared);

		if (defense == null)
			return null;

		var target = defense.Value;
		var bomber = context.World.Map.Rules.Actors[airstrike.UnitType].TraitInfoOrDefault<AircraftInfo>();

		if (bomber == null || bomber.Speed <= 0)
			return target;

		var delta = new WVec(0, -1024, 0).Rotate(WRot.FromYaw((target - airfield.CenterPosition).Yaw));
		var flight = (context.World.Map.DistanceToEdge(target, -delta) + airstrike.Cordon).Length / bomber.Speed;
		var march = (target - approach.From).HorizontalLength / approach.Speed;

		return march - flight <= context.Info.AirstrikeLead ? target : null;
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
