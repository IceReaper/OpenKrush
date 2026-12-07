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
// Airstrikes are tactical: a ready one makes the army attack, see ArmyManager.WantsToAttack, and hits the defense the
// army runs into shortly before it arrives, so it breaks through right there. When the army has no chance, it flies
// alone: at towers first, then at strong armies, then at anything else.
public class SuperweaponManager : IBotManager
{
	private readonly Dictionary<string, int> readySince = new();

	// Where this bot's airstrikes went recently: allied bots never strike the same spot at the same time, a second
	// strike on what the first one destroys would be wasted.
	private readonly List<(WPos Target, int Tick)> strikes = new();

	private static bool Reserved(BotContext context, WPos position)
	{
		var range = WDist.FromCells(5).LengthSquared;

		return context.AlliedSuperweapons()
			.Any(
				ally => ally.strikes.Any(
					strike => context.World.WorldTick - strike.Tick < context.Info.AirstrikeReservation && (strike.Target - position).HorizontalLengthSquared <= range
				)
			);
	}

	private void Strike(BotContext context, SupportPowerInstance power, Actor manager, WPos target)
	{
		this.strikes.RemoveAll(strike => context.World.WorldTick - strike.Tick >= context.Info.AirstrikeReservation);
		this.strikes.Add((target, context.World.WorldTick));

		// No direction picked: the power chooses one itself.
		context.Bot.QueueOrder(new(power.Key, manager, Target.FromPos(target), false) { SuppressVisualFeedback = true, ExtraData = uint.MaxValue });
	}

	public void Tick(BotContext context)
	{
		var manager = context.Player.PlayerActor.TraitOrDefault<SupportPowerManager>();

		context.ReadyAirstrikes = 0;

		if (manager == null)
			return;

		foreach (var power in manager.Powers.Values.Where(power => power.Ready && !power.Disabled))
		{
			var alone = false;

			if (power.Info is AirstrikePowerInfo airstrike && power.Instances.FirstOrDefault()?.Self is { IsInWorld: true } airfield)
			{
				var since = this.readySince.TryGetValue(power.Key, out var tick) ? tick : this.readySince[power.Key] = context.World.WorldTick;
				alone = context.AirstrikeAlone || context.World.WorldTick - since >= context.Info.AirstrikePatience;

				if (!alone)
				{
					context.ReadyAirstrikes += context.World.Map.Rules.Actors[airstrike.UnitType].TraitInfoOrDefault<ValuedInfo>()?.Cost * airstrike.SquadSize ?? 0;

					var strike = SuperweaponManager.TimedStrike(context, airstrike, airfield);

					if (strike == null)
						continue;

					this.readySince.Remove(power.Key);
					this.Strike(context, power, manager.Self, strike.Value);

					continue;
				}
			}

			this.readySince.Remove(power.Key);

			var target = alone ? SuperweaponManager.FindAirstrikeTarget(context) : SuperweaponManager.FindTarget(context);

			if (target == null)
				return;

			this.Strike(context, power, manager.Self, target.Value);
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
			.Where(position => (position - approach.Goal).HorizontalLengthSquared <= range && !SuperweaponManager.Reserved(context, position))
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

	// Towers stop attacks, so they go first. Without towers known, a strong army is worth it, else any building.
	private static WPos? FindAirstrikeTarget(BotContext context)
	{
		var towers = context.RememberedEnemyBuildings.Where(frozen => context.Roles.Is(frozen.Info, BotRoles.Role.Defense))
			.Select(frozen => (frozen.CenterPosition, Value: context.Cost(frozen.Info)))
			.ToArray();

		var armies = context.VisibleEnemies.Where(actor => context.Roles.Is(actor.Info, BotRoles.Role.Combat))
			.Select(actor => (actor.CenterPosition, Value: context.Cost(actor.Info)))
			.ToArray();

		var buildings = context.RememberedEnemyBuildings.Select(frozen => (frozen.CenterPosition, Value: context.Cost(frozen.Info))).ToArray();

		return SuperweaponManager.BestSpot(context, towers, 1)
			?? SuperweaponManager.BestSpot(context, armies, context.Info.AirstrikeArmyValue)
			?? SuperweaponManager.BestSpot(context, buildings, 1);
	}

	private static WPos? FindTarget(BotContext context)
	{
		var spots = context.VisibleEnemies.Select(actor => (actor.CenterPosition, Value: context.Cost(actor.Info)))
			.Concat(context.RememberedEnemyBuildings.Select(frozen => (frozen.CenterPosition, Value: context.Cost(frozen.Info))))
			.ToArray();

		return SuperweaponManager.BestSpot(context, spots, 500);
	}

	// The spot where the most value stands close together, at least minimum, away from own and allied actors.
	private static WPos? BestSpot(BotContext context, (WPos CenterPosition, int Value)[] spots, int minimum)
	{
		var friends = context.World.Actors.Where(
				actor => actor.IsInWorld && !actor.IsDead && actor.Owner.IsAlliedWith(context.Player) && context.Roles.IsAny(actor.Info, BotRoles.Role.Combat | BotRoles.Role.Building)
			)
			.Select(actor => actor.CenterPosition)
			.ToArray();

		var radius = WDist.FromCells(3).LengthSquared;

		return spots.Where(spot => friends.All(friend => (friend - spot.CenterPosition).HorizontalLengthSquared > radius * 4))
			.Where(spot => !SuperweaponManager.Reserved(context, spot.CenterPosition))
			.Select(spot => (spot.CenterPosition, Value: spots.Where(other => (other.CenterPosition - spot.CenterPosition).HorizontalLengthSquared <= radius).Sum(other => other.Value)))
			.Where(spot => spot.Value >= minimum)
			.Select(spot => ((WPos, int)?)spot)
			.MaxByOrDefault(spot => spot!.Value.Item2)?.Item1;
	}
}
