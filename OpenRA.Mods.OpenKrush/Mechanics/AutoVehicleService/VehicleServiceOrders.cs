// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Traits.BotModules.Squads;
using OpenRA.Mods.OpenKrush.Mechanics.Repairbays.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.AutoVehicleService;

public sealed class VehicleServiceOrders : IResolveOrder, IBotTick
{
	public void ResolveOrder(Actor self, Order order)
	{
		if (!(order.OrderString != "AutoVehicleServiceToggle") && self.Owner.PlayerActor == self)
		{
			VehicleServiceManager vehicleServiceManager = self.World.WorldActor.TraitOrDefault<VehicleServiceManager>();
			vehicleServiceManager?.SetEnabled(self.Owner, !vehicleServiceManager.Enabled(self.Owner));
		}
	}

	public void BotTick(IBot bot)
	{
		Player player = bot.Player;
		if (player.World.WorldTick % 25 != 0)
		{
			return;
		}
		SquadManagerBotModule squadManagerBotModule = player.PlayerActor.TraitOrDefault<SquadManagerBotModule>();
		if (squadManagerBotModule == null || squadManagerBotModule.IsTraitDisabled)
		{
			return;
		}
		var list = ServiceReflection.Read(squadManagerBotModule, "activeUnits") as List<Actor>;
		var list2 = ServiceReflection.Read(squadManagerBotModule, "unitsHangingAroundTheBase") as List<Actor>;
		if (list == null || list2 == null)
		{
			return;
		}
		VehicleServiceManager vehicleServiceManager = player.World.WorldActor.TraitOrDefault<VehicleServiceManager>();
		HashSet<Actor> hashSet = new HashSet<Actor>(list2);
		foreach (Squad squad2 in squadManagerBotModule.Squads)
		{
			foreach (Actor unit in squad2.Units)
			{
				hashSet.Add(unit);
			}
		}
		foreach (Actor item in list)
		{
			if (!VehicleServiceManager.Live(item) || item.Owner != player || !item.IsIdle || hashSet.Contains(item) || !item.Info.HasTraitInfo<RepairableVehicleInfo>() || !item.Info.HasTraitInfo<MobileInfo>() || !item.Info.HasTraitInfo<ArmamentInfo>() || !item.Info.HasTraitInfo<AttackBaseInfo>() || squadManagerBotModule.Info.ExcludeFromSquadsTypes.Contains(item.Info.Name) || (vehicleServiceManager != null && vehicleServiceManager.JobFor(item) != null))
			{
				continue;
			}
			Squad? squad = null;
			Actor? actor = null;
			long num = long.MaxValue;
			foreach (Squad squad3 in squadManagerBotModule.Squads)
			{
				if ((squad3.Type != SquadType.Assault && squad3.Type != SquadType.Rush) || !squad3.IsValid || !squad3.IsTargetValid)
				{
					continue;
				}
				var obj = ServiceReflection.Read(ServiceReflection.Read(squad3, "FuzzyStateMachine"), "currentState");
				if (obj != null && obj.GetType().Name == "GroundUnitsFleeState")
				{
					continue;
				}
				foreach (Actor unit2 in squad3.Units)
				{
					if (VehicleServiceManager.Live(unit2) && unit2.Owner == player && (vehicleServiceManager == null || vehicleServiceManager.JobFor(unit2) == null))
					{
						long num2 = (unit2.Location - item.Location).LengthSquared;
						if (num2 < num)
						{
							num = num2;
							squad = squad3;
							actor = unit2;
						}
					}
				}
			}
			if (squad != null && actor != null)
			{
				squad.Units.Add(item);
				bot.QueueOrder(new Order("AttackMove", item, Target.FromCell(player.World, actor.Location), queued: false));
			}
			else
			{
				list2.Add(item);
			}
			hashSet.Add(item);
		}
	}
}
