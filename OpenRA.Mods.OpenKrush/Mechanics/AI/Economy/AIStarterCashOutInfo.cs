// SPDX-License-Identifier: GPL-3.0-or-later

using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.AI.Economy;

public sealed class AIStarterCashOutInfo : TraitInfo, Requires<SpawnStartingUnitsInfo>
{
	public override object Create(ActorInitializer init)
	{
		return new AIStarterCashOut();
	}
}
