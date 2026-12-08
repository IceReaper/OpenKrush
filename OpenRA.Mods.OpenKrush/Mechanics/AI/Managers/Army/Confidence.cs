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

namespace OpenRA.Mods.OpenKrush.Mechanics.AI.Managers.Army;

// How sure the bot wants to be before it picks a fight.
public static class Confidence
{
	// The share of the known hostile strength, in percent, the bot wants to bring along. Right after an attack it wants
	// to be clearly stronger; waiting, it drops steadily, below even and on, so the bot does not dig in forever.
	public static long Percent(BotContext context, int since)
	{
		var steps = (context.World.WorldTick - since) / Math.Max(context.Info.ConfidenceInterval, 1);

		return Math.Max(0, context.Info.Confidence - steps * context.Info.ConfidenceDecay);
	}
}
