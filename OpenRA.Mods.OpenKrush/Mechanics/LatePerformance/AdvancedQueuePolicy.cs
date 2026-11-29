// SPDX-License-Identifier: GPL-3.0-or-later

using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.OpenKrush.Mechanics.Production.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.LatePerformance;

public static class AdvancedQueuePolicy
{
	public static bool IsBuildable(ProductionQueue queue, ActorInfo item)
	{
		return ((AdvancedProductionQueue)queue).IsQueuedItemStillBuildable(item);
	}
}
