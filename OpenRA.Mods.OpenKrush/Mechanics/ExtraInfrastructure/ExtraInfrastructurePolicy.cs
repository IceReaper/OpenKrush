// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using OpenRA.Mods.OpenKrush.Mechanics.Researching;
using OpenRA.Mods.OpenKrush.Mechanics.Researching.Traits;
using OpenRA.Support;
using OpenRA.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.ExtraInfrastructure;

public static class ExtraInfrastructurePolicy
{
	public static bool AllowsAutomatic(Actor lab, Order order)
	{
		if (order.OrderString != "ResearchAuto" || order.Target.Type != TargetType.Actor)
		{
			return true;
		}
		Actor actor = order.Target.Actor;
		if (actor.Owner.IsBot)
		{
			return new InfrastructureResearchState(lab.World).Allows(actor);
		}
		return true;
	}

	public static Actor? SelectTarget(Actor lab, IEnumerable<Actor> candidates, MersenneTwister random, bool preferLowOwn)
	{
		List<Actor> list = new List<Actor>();
		List<Actor> list2 = new List<Actor>();
		InfrastructureResearchState infrastructureResearchState = new InfrastructureResearchState(lab.World);
		foreach (Actor candidate in candidates)
		{
			if (infrastructureResearchState.Allows(candidate) && ResearchUtils.GetAction(lab, candidate) == ResearchAction.Start)
			{
				if (candidate.Owner == lab.Owner)
				{
					list.Add(candidate);
				}
				else
				{
					list2.Add(candidate);
				}
			}
		}
		if (list.Count != 0)
		{
			if (preferLowOwn)
			{
				int num = int.MaxValue;
				foreach (Actor item in list)
				{
					num = Math.Min(num, item.TraitOrDefault<Researchable>().Level);
				}
				List<Actor> list3 = new List<Actor>();
				foreach (Actor item2 in list)
				{
					if (item2.TraitOrDefault<Researchable>().Level == num)
					{
						list3.Add(item2);
					}
				}
				return list3[random.Next(0, list3.Count)];
			}
			return list[random.Next(0, list.Count)];
		}
		if (list2.Count != 0)
		{
			return list2[random.Next(0, list2.Count)];
		}
		return null;
	}
}
