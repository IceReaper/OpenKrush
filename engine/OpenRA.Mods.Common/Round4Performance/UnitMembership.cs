// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using System.Runtime.CompilerServices;
using OpenRA.Mods.Common.Traits;

namespace OpenRA.Mods.Common.Round4Performance;

public sealed class UnitMembership
{

	private static readonly ConditionalWeakTable<SquadManagerBotModule, HashSet<Actor>> sets = new ConditionalWeakTable<SquadManagerBotModule, HashSet<Actor>>();

	private static HashSet<Actor> Create(SquadManagerBotModule module)
	{
		return new HashSet<Actor>();
	}

	public static HashSet<Actor> For(SquadManagerBotModule module, List<Actor> actors)
	{
		HashSet<Actor> value = sets.GetValue(module, Create);
		value.Clear();
		foreach (Actor actor in actors)
		{
			value.Add(actor);
		}
		return value;
	}
}
