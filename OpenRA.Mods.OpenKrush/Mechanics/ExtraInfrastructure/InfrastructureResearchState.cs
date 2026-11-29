// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using OpenRA.Mods.OpenKrush.Mechanics.Oil.Traits;
using OpenRA.Mods.OpenKrush.Mechanics.Repairbays.Traits;
using OpenRA.Mods.OpenKrush.Mechanics.Researching.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.ExtraInfrastructure;

public sealed class InfrastructureResearchState
{
	public readonly HashSet<Actor> Extras = new HashSet<Actor>();

	public readonly HashSet<Player> CorePending = new HashSet<Player>();

	public InfrastructureResearchState(World world)
	{
		Dictionary<Player, List<Actor>> dictionary = new Dictionary<Player, List<Actor>>();
		Dictionary<Player, List<Actor>> dictionary2 = new Dictionary<Player, List<Actor>>();
		foreach (Actor actor in world.Actors)
		{
			if (!Live(actor) || !actor.Owner.IsBot)
			{
				continue;
			}
			Dictionary<Player, List<Actor>>? dictionary3 = null;
			if (actor.Info.HasTraitInfo<PowerStationInfo>())
			{
				dictionary3 = dictionary;
			}
			else if (actor.Info.HasTraitInfo<RepairsVehiclesInfo>())
			{
				dictionary3 = dictionary2;
			}
			if (dictionary3 != null)
			{
				if (!dictionary3.TryGetValue(actor.Owner, out var value))
				{
					value = new List<Actor>();
					dictionary3.Add(actor.Owner, value);
				}
				value.Add(actor);
			}
		}
		AddExtras(dictionary, 4);
		AddExtras(dictionary2, 1);
		foreach (Actor actor2 in world.Actors)
		{
			if (Live(actor2) && actor2.Owner.IsBot && !Extras.Contains(actor2))
			{
				Researchable researchable = actor2.TraitOrDefault<Researchable>();
				if (researchable != null && researchable.Level < researchable.MaxLevel)
				{
					CorePending.Add(actor2.Owner);
				}
			}
		}
	}

	private static bool Live(Actor actor)
	{
		if (actor != null && actor.IsInWorld && !actor.IsDead)
		{
			return !actor.Disposed;
		}
		return false;
	}

	private void AddExtras(Dictionary<Player, List<Actor>> groups, int baseline)
	{
		foreach (KeyValuePair<Player, List<Actor>> group in groups)
		{
			for (int i = 1; i < group.Value.Count; i++)
			{
				Actor actor = group.Value[i];
				int num = i;
				while (num > 0 && group.Value[num - 1].ActorID > actor.ActorID)
				{
					group.Value[num] = group.Value[num - 1];
					num--;
				}
				group.Value[num] = actor;
			}
			for (int j = baseline; j < group.Value.Count; j++)
			{
				Extras.Add(group.Value[j]);
			}
		}
	}

	public bool Allows(Actor target)
	{
		if (Extras.Contains(target))
		{
			return !CorePending.Contains(target.Owner);
		}
		return true;
	}
}
