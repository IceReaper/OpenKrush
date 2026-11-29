// SPDX-License-Identifier: GPL-3.0-or-later

using OpenRA.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.AutoGarrison;

public sealed class AutoGarrisonManagerInfo : TraitInfo
{
	public override object Create(ActorInitializer init)
	{
		return new AutoGarrisonManager(init.Self.World);
	}
}
