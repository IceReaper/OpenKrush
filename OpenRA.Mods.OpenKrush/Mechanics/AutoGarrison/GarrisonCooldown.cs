// SPDX-License-Identifier: GPL-3.0-or-later

namespace OpenRA.Mods.OpenKrush.Mechanics.AutoGarrison;

public sealed class GarrisonCooldown
{
	public Actor Source;

	public Actor Target;

	public int Until;

	public GarrisonCooldown(Actor source, Actor target, int until)
	{
		Source = source;
		Target = target;
		Until = until;
	}
}
