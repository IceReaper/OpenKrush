// SPDX-License-Identifier: GPL-3.0-or-later

using OpenRA.Mods.Common.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.AI.Economy;

public sealed class HumanRefineryGiftInfo : FreeActorInfo
{
	public override object Create(ActorInitializer init)
	{
		return new HumanRefineryGift(init, this);
	}
}
