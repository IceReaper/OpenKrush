// SPDX-License-Identifier: GPL-3.0-or-later

using OpenRA.Mods.OpenKrush.Mechanics.Docking.Activities;
using OpenRA.Mods.OpenKrush.Mechanics.Repairbays.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.AutoVehicleService;

public static class VehicleServiceHooks
{
	public static void ManualOrder(Actor unit, Order order)
	{
		unit.World.WorldActor.TraitOrDefault<VehicleServiceManager>()?.ManualOrder(unit, order);
	}

	public static bool AllowRally(Actor unit)
	{
		VehicleServiceManager vehicleServiceManager = unit.World.WorldActor.TraitOrDefault<VehicleServiceManager>();
		if (vehicleServiceManager != null)
		{
			return !vehicleServiceManager.SuppressRally(unit);
		}
		return true;
	}

	internal static void CheckAlliedRepairAccess(Actor unit, OpenRA.Mods.OpenKrush.Mechanics.Docking.Activities.Docking docking)
	{
		if (!docking.IsCanceling && docking.DockActor.Info.HasTraitInfo<RepairsVehiclesInfo>() && !VehicleRepairAccess.Allowed(docking.DockActor, unit))
		{
			docking.Cancel(unit, keepQueue: true);
		}
	}

	internal static bool AllowRepairRally(Actor unit, OpenRA.Mods.OpenKrush.Mechanics.Docking.Activities.Docking docking)
	{
		Actor dockActor = docking.DockActor;
		if (AllowRally(unit))
		{
			if (dockActor.Owner != unit.Owner)
			{
				return !dockActor.Info.HasTraitInfo<RepairsVehiclesInfo>();
			}
			return true;
		}
		return false;
	}
}
