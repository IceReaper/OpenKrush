// SPDX-License-Identifier: GPL-3.0-or-later

namespace OpenRA.Mods.OpenKrush.Mechanics.AutoGarrison;

public static class AutoGarrisonInput
{
	public static void ManualOrder(Actor unit)
	{
		unit.World.WorldActor.TraitOrDefault<AutoGarrisonManager>()?.TakeManualControl(unit);
	}
}
