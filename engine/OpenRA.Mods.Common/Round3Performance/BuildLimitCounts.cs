// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using OpenRA.Mods.Common.Traits;

namespace OpenRA.Mods.Common.Round3Performance;

public sealed class BuildLimitCounts
{

	private static readonly ConditionalWeakTable<World, BuildLimitCounts> cache = new ConditionalWeakTable<World, BuildLimitCounts>();

	private readonly Dictionary<Player, Dictionary<string, int>> owners = new Dictionary<Player, Dictionary<string, int>>();

	private long version = -1L;

	public long Rebuilds;

	private static BuildLimitCounts Create(World world)
	{
		return new BuildLimitCounts();
	}

	public static int Count(World world, Player owner, string name)
	{
		BuildLimitCounts value = cache.GetValue(world, Create);
		if (value.version != world.ActorQueryVersion)
		{
			foreach (Dictionary<string, int> value6 in value.owners.Values)
			{
				value6.Clear();
			}
			foreach (Actor item in world.ActorsHavingTrait<Buildable>())
			{
				if (item.Owner != null)
				{
					if (!value.owners.TryGetValue(item.Owner, out var value2))
					{
						value2 = new Dictionary<string, int>(StringComparer.Ordinal);
						value.owners.Add(item.Owner, value2);
					}
					value2.TryGetValue(item.Info.Name, out var value3);
					value2[item.Info.Name] = value3 + 1;
				}
			}
			value.version = world.ActorQueryVersion;
			value.Rebuilds++;
		}
		if (owner == null || !value.owners.TryGetValue(owner, out var value4) || !value4.TryGetValue(name, out var value5))
		{
			return 0;
		}
		return value5;
	}
}
