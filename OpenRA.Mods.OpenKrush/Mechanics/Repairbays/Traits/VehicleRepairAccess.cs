// SPDX-License-Identifier: GPL-3.0-or-later

using OpenRA.Mods.OpenKrush.Mechanics.AutoVehicleService;
using OpenRA.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.Repairbays.Traits;

internal static class VehicleRepairAccess
{
	public static bool SameSide(Player owner, Player guest)
	{
		if (owner != null && guest != null)
		{
			if (owner != guest)
			{
				if (owner.RelationshipWith(guest) == PlayerRelationship.Ally)
				{
					return guest.RelationshipWith(owner) == PlayerRelationship.Ally;
				}
				return false;
			}
			return true;
		}
		return false;
	}

	public static bool Allowed(Actor bay, Actor unit)
	{
		if (!VehicleServiceManager.Live(bay) || !VehicleServiceManager.Live(unit) || bay.World != unit.World || !SameSide(bay.Owner, unit.Owner) || bay.Owner.WinState == WinState.Lost || unit.Owner.WinState == WinState.Lost)
		{
			return false;
		}
		VehicleServiceManager vehicleServiceManager = bay.World.WorldActor.TraitOrDefault<VehicleServiceManager>();
		if (vehicleServiceManager != null)
		{
			if (vehicleServiceManager.Active(bay.Owner))
			{
				return vehicleServiceManager.Active(unit.Owner);
			}
			return false;
		}
		return true;
	}
}
