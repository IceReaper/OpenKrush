// SPDX-License-Identifier: GPL-3.0-or-later

namespace OpenRA.Mods.OpenKrush.Mechanics.AutoGarrison;

public sealed class GarrisonTicket
{
	public readonly GarrisonJob Job;

	public GarrisonTicket(GarrisonJob job)
	{
		Job = job;
	}
}
