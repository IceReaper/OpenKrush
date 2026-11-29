// SPDX-License-Identifier: GPL-3.0-or-later

using OpenRA.Mods.Common.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.AI.Economy;

public sealed class HumanRefineryGift : FreeActor
{
	public HumanRefineryGift(ActorInitializer init, FreeActorInfo info)
		: base(init, info)
	{
	}

	protected override void TraitEnabled(Actor self)
	{
		if (allowSpawn)
		{
			allowSpawn = Info.AllowRespawn;
			self.World.AddFrameEndTask(new PendingHumanRefineryGift(self, Info).Execute);
		}
	}
}
