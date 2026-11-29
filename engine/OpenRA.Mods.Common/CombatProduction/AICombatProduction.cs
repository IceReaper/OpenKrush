// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using OpenRA.Mods.Common.Traits;
using OpenRA.Support;
using OpenRA.Traits;

namespace OpenRA.Mods.Common.CombatProduction;

public static class AICombatProduction
{
	private static readonly ConditionalWeakTable<ActorInfo, CombatUnitClass> classes = new ConditionalWeakTable<ActorInfo, CombatUnitClass>();

	private static readonly ConditionalWeakTable<ActorInfo, CombatUnitClass>.CreateValueCallback classify = Classify;

	private static CombatUnitClass Classify(ActorInfo unit)
	{
		return new CombatUnitClass(unit);
	}

	public static int Level(ActorInfo unit)
	{
		return classes.GetValue(unit, classify).Level;
	}

	public static bool Applies(World world)
	{
		if (world.Map.Rules.Actors.ContainsKey("survivors_vehicle_4x4pickup"))
		{
			return world.Map.Rules.Actors.ContainsKey("evolved_vehicle_bikeandsidecar");
		}
		return false;
	}

	public static SortedDictionary<int, List<CombatProductionChoice>> Candidates(World world, Player player, UnitBuilderBotModuleInfo info, string category)
	{
		SortedDictionary<int, List<CombatProductionChoice>> sortedDictionary = new SortedDictionary<int, List<CombatProductionChoice>>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		Dictionary<string, int> dictionary = CappedUnitCounts(world, player, info);
		foreach (ProductionQueue item in AIUtils.FindQueues(player, category))
		{
			if (!item.Actor.IsInWorld || item.Actor.IsDead || item.Actor.Disposed || item.AllQueued().Any())
			{
				continue;
			}
			foreach (ActorInfo item2 in item.BuildableItems())
			{
				string name = item2.Name;
				if ((info.UnitsToBuild != null && !info.UnitsToBuild.ContainsKey(name)) || (info.UnitDelays != null && info.UnitDelays.TryGetValue(name, out var value) && value > world.WorldTick) || (info.UnitLimits != null && info.UnitLimits.TryGetValue(name, out var value2) && dictionary[name] >= value2))
				{
					continue;
				}
				int num = Level(item2);
				if (num >= 0 && !hashSet.Contains(name) && HasAircraftFacilities(world, player, item2))
				{
					hashSet.Add(name);
					if (!sortedDictionary.TryGetValue(num, out var value3))
					{
						value3 = new List<CombatProductionChoice>();
						sortedDictionary.Add(num, value3);
					}
					value3.Add(new CombatProductionChoice(item2, item));
				}
			}
		}
		return sortedDictionary;
	}

	private static Dictionary<string, int> CappedUnitCounts(World world, Player player, UnitBuilderBotModuleInfo info)
	{
		Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.Ordinal);
		if (info.UnitLimits == null || info.UnitLimits.Count == 0)
		{
			return dictionary;
		}
		foreach (string key in info.UnitLimits.Keys)
		{
			dictionary.Add(key, 0);
		}
		foreach (Actor actor in world.Actors)
		{
			if (actor.Owner == player && actor.IsInWorld && !actor.IsDead && !actor.Disposed && dictionary.TryGetValue(actor.Info.Name, out var value))
			{
				dictionary[actor.Info.Name] = value + 1;
			}
		}
		foreach (TraitPair<ProductionQueue> item in world.ActorsWithTrait<ProductionQueue>())
		{
			if (item.Actor.Owner != player || item.Actor.IsDead || !item.Actor.IsInWorld || !info.UnitQueues.Contains(item.Trait.Info.Type))
			{
				continue;
			}
			foreach (ProductionItem item2 in item.Trait.AllQueued())
			{
				if (dictionary.TryGetValue(item2.Item, out var value2))
				{
					dictionary[item2.Item] = value2 + 1;
				}
			}
		}
		return dictionary;
	}

	private static bool HasAircraftFacilities(World world, Player player, ActorInfo unit)
	{
		if (!unit.HasTraitInfo<AircraftInfo>())
		{
			return true;
		}
		RearmableInfo rearmableInfo = unit.TraitInfoOrDefault<RearmableInfo>();
		if (rearmableInfo == null)
		{
			return true;
		}
		int num = 0;
		int num2 = 0;
		foreach (Actor actor in world.Actors)
		{
			if (actor.Owner == player && actor.IsInWorld && !actor.IsDead)
			{
				if (actor.Info.Name == unit.Name)
				{
					num2++;
				}
				if (actor.Info.HasTraitInfo<BuildingInfo>() && rearmableInfo.RearmActors.Contains(actor.Info.Name))
				{
					num++;
				}
			}
		}
		return num2 < num;
	}

	public static int Weight(int highest, int level)
	{
		int num = 32768;
		int num2 = highest - level;
		while (num2 > 0 && num > 1)
		{
			num = Math.Max(1, num * 5 / 8);
			num2--;
		}
		return num;
	}

	public static CombatProductionChoice Pick(SortedDictionary<int, List<CombatProductionChoice>> tiers, MersenneTwister random)
	{
		if (tiers.Count == 0)
		{
			return null;
		}
		int highest = 0;
		foreach (int key in tiers.Keys)
		{
			highest = key;
		}
		int num = 0;
		foreach (int key2 in tiers.Keys)
		{
			num += Weight(highest, key2);
		}
		int num2 = random.Next(num);
		foreach (KeyValuePair<int, List<CombatProductionChoice>> tier in tiers)
		{
			num2 -= Weight(highest, tier.Key);
			if (num2 < 0)
			{
				return tier.Value[random.Next(tier.Value.Count)];
			}
		}
		return null;
	}

	public static void Build(IBot bot, World world, Player player, UnitBuilderBotModuleInfo info, string category)
	{
		CombatProductionChoice combatProductionChoice = Pick(Candidates(world, player, info, category), world.LocalRandom);
		if (combatProductionChoice != null)
		{
			bot.QueueOrder(Order.StartProduction(combatProductionChoice.Queue.Actor, combatProductionChoice.Unit.Name, 1));
		}
	}
}
