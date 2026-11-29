#region Copyright & License Information
/*
 * Copyright 2007-2021 The OpenRA Developers (see AUTHORS)
 * This file is part of OpenRA, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */
#endregion

using OpenRA.Support;
using Activity = OpenRA.Activities.Activity;

namespace OpenRA.Traits
{
	public static class ActivityUtils
	{
		public static Activity RunActivity(Actor self, Activity act)
		{
			if (act == null)
			{
				return null;
			}

			PerfTickLogger perfTickLogger = (Game.Settings.Debug.EnableSimulationPerfLogging ? new PerfTickLogger() : null);
			perfTickLogger?.Start();
			while (act != null)
			{
				Activity activity = act;
				act = activity.TickOuter(self);
				perfTickLogger?.LogTickAndRestartTimer("Activity", activity);
				if (act == activity)
				{
					break;
				}
			}

			return act;
		}
	}
}
