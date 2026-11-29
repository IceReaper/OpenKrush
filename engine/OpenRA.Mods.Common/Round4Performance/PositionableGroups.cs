// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using System.Runtime.CompilerServices;
using OpenRA.Mods.Common.Traits;

namespace OpenRA.Mods.Common.Round4Performance;

public sealed class PositionableGroups
{

	private static readonly ConditionalWeakTable<World, PositionableGroups> cache = new ConditionalWeakTable<World, PositionableGroups>();

	private readonly Dictionary<Player, List<Actor>> owners = new Dictionary<Player, List<Actor>>();

	private readonly List<Actor> empty = new List<Actor>();

	private long version = -1L;

	private static PositionableGroups Create(World world)
	{
		return new PositionableGroups();
	}

	public static List<Actor> For(World world, Player owner)
	{
		PositionableGroups value = cache.GetValue(world, Create);
		if (value.version != world.ActorQueryVersion)
		{
			foreach (List<Actor> value4 in value.owners.Values)
			{
				value4.Clear();
			}
			foreach (Actor item in world.ActorsHavingTrait<IPositionable>())
			{
				if (item.Owner != null)
				{
					if (!value.owners.TryGetValue(item.Owner, out var value2))
					{
						value2 = new List<Actor>();
						value.owners.Add(item.Owner, value2);
					}
					value2.Add(item);
				}
			}
			value.version = world.ActorQueryVersion;
		}
		if (owner == null || !value.owners.TryGetValue(owner, out var value3))
		{
			return value.empty;
		}
		return value3;
	}
}
