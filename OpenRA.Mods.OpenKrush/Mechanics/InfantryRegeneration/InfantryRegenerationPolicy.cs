// SPDX-License-Identifier: GPL-3.0-or-later

namespace OpenRA.Mods.OpenKrush.Mechanics.InfantryRegeneration;

public static class InfantryRegenerationPolicy
{
	public static bool UsesPassive(Actor self)
	{
		return self.Info.HasTraitInfo<InfantryRegenerationInfo>();
	}
}
