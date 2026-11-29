// SPDX-License-Identifier: GPL-3.0-or-later

using OpenRA.Mods.OpenKrush.Mechanics.Production.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.AutoGarrison;

public sealed class AutoGarrisonQueueInfo : AdvancedProductionQueueInfo
{
	public override object Create(ActorInitializer init)
	{
		return new AutoGarrisonQueue(init, this);
	}
}
