// SPDX-License-Identifier: GPL-3.0-or-later

using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.InfantryRegeneration;

public sealed class InfantryRegenerationInfo : ConditionalTraitInfo, Requires<IHealthInfo>
{
	public readonly int CombatDelay = 250;

	public readonly int Interval = 25;

	public readonly int Percentage = 1;

	public override object Create(ActorInitializer init)
	{
		return new InfantryRegeneration(init.Self, this);
	}
}
