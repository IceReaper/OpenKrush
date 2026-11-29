// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Linq;
using System.Runtime.CompilerServices;
using OpenRA.Mods.Common.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.Round9Performance;

internal sealed class ProductionRuleFacts
{

	private static readonly ConditionalWeakTable<ActorInfo, ProductionRuleFacts> facts = new ConditionalWeakTable<ActorInfo, ProductionRuleFacts>();

	private readonly string[] provides;

	public readonly string ResearchKey;

	private ProductionRuleFacts(ActorInfo actor)
	{
		ResearchKey = "ACTOR::" + actor.Name;
		provides = (from trait in actor.TraitInfos<ProvidesPrerequisiteInfo>()
			select trait.Prerequisite).ToArray();
	}

	private static ProductionRuleFacts Create(ActorInfo actor)
	{
		return new ProductionRuleFacts(actor);
	}

	public static ProductionRuleFacts For(ActorInfo actor)
	{
		return facts.GetValue(actor, Create);
	}

	public bool Provides(BuildableInfo buildable)
	{
		string[] array = provides;
		foreach (string a in array)
		{
			string[] prerequisites = buildable.Prerequisites;
			foreach (string b in prerequisites)
			{
				if (string.Equals(a, b, StringComparison.Ordinal))
				{
					return true;
				}
			}
		}
		return false;
	}
}
