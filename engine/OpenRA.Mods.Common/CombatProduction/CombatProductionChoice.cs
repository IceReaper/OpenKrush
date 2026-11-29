// SPDX-License-Identifier: GPL-3.0-or-later

using OpenRA.Mods.Common.Traits;

namespace OpenRA.Mods.Common.CombatProduction;

public sealed class CombatProductionChoice
{
	public readonly ActorInfo Unit;

	public readonly ProductionQueue Queue;

	public CombatProductionChoice(ActorInfo unit, ProductionQueue queue)
	{
		Unit = unit;
		Queue = queue;
	}
}
