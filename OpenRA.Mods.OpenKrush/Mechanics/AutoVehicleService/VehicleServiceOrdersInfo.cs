// SPDX-License-Identifier: GPL-3.0-or-later

using OpenRA.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.AutoVehicleService;

public sealed class VehicleServiceOrdersInfo : TraitInfo
{
	public override object Create(ActorInitializer init)
	{
		return new VehicleServiceOrders();
	}
}
