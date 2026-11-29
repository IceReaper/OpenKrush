// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using OpenRA.Mods.Common.Traits;

namespace OpenRA.Mods.Common.LatePerformance;

public static class QueueCancellationPerformance
{
	private static Func<ProductionQueue, ActorInfo, bool> canBuild;

	public static void Register(Func<ProductionQueue, ActorInfo, bool> callback)
	{
		canBuild = callback;
	}

	public static bool TryCancel(ProductionQueue producer, List<ProductionItem> queue, PlayerResources resources)
	{
		Func<ProductionQueue, ActorInfo, bool> func = canBuild;
		if (func == null)
		{
			return false;
		}
		string fullName = producer.GetType().FullName;
		if (fullName != "OpenRA.Mods.OpenKrush.Mechanics.Production.Traits.AdvancedProductionQueue" && fullName != "OpenRA.Mods.OpenKrush.Mechanics.Construction.Traits.SelfConstructingProductionQueue" && fullName != "OpenRA.Mods.OpenKrush.Mechanics.AutoGarrison.AutoGarrisonQueue")
		{
			return false;
		}
		if (queue.Count == 0)
		{
			return true;
		}
		ProductionQueue productionQueue = producer;
		Dictionary<string, bool> dictionary = productionQueue.Round17TakeEligibility();
		try
		{
			ActorInfoDictionary actors = producer.Actor.World.Map.Rules.Actors;
			foreach (ProductionItem item in queue)
			{
				if (!dictionary.ContainsKey(item.Item))
				{
					dictionary.Add(item.Item, actors.TryGetValue(item.Item, out var value) && func(producer, value));
				}
			}
			for (int num = queue.Count - 1; num >= 0; num--)
			{
				ProductionItem productionItem = queue[num];
				if (!dictionary[productionItem.Item])
				{
					resources.GiveCash(productionItem.TotalCost - productionItem.RemainingCost);
					producer.EndProduction(productionItem);
				}
			}
			return true;
		}
		finally
		{
			productionQueue.Round17ReturnEligibility(dictionary);
		}
	}
}
