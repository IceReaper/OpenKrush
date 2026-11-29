// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using OpenRA.Mods.Common.Traits;

namespace OpenRA.Mods.Common.Performance;

public sealed class ProjectileLineTraits
{
	public readonly HitShape[] Shapes;

	public readonly IBlocksProjectiles[] Blockers;

	public ProjectileLineTraits(Actor actor)
	{
		List<HitShape> list = new List<HitShape>();
		foreach (HitShape item in actor.TraitsImplementing<HitShape>())
		{
			list.Add(item);
		}
		Shapes = list.ToArray();
		List<IBlocksProjectiles> list2 = new List<IBlocksProjectiles>();
		foreach (IBlocksProjectiles item2 in actor.TraitsImplementing<IBlocksProjectiles>())
		{
			list2.Add(item2);
		}
		Blockers = list2.ToArray();
	}
}
