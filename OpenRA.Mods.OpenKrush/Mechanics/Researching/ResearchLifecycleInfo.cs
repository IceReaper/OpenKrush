// SPDX-License-Identifier: GPL-3.0-or-later

using OpenRA.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.Researching;

public sealed class ResearchLifecycleInfo : TraitInfo
{
	public override object Create(ActorInitializer init)
	{
		return new ResearchLifecycle(init.Self.World);
	}
}
