// SPDX-License-Identifier: GPL-3.0-or-later

namespace OpenRA.Mods.OpenKrush.Mechanics.AutoVehicleService;

public sealed class ServiceCooldown
{
	public Actor Unit;

	public Actor? Bay;

	public int Until;

	public ServiceCooldown(Actor unit, Actor? bay, int until)
	{
		Unit = unit;
		Bay = bay;
		Until = until;
	}
}
