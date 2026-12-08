#region Copyright & License Information

/*
 * Copyright 2007-2026 The OpenKrush Developers (see AUTHORS)
 * This file is part of OpenKrush, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */

#endregion

namespace OpenRA.Mods.OpenKrush.Mechanics.AI.Managers;

using Role = BotRoles.Role;

// Keeps the unit factories busy with combat units, preferring the strongest types the bot can afford.
public class ProductionManager : IBotManager
{
	private const int Choices = 3;

	public void Tick(BotContext context)
	{
		if (context.EconomyFirst || context.OwnWith(Role.Combat).Count() >= context.Info.MaximumUnits)
			return;

		// Factories build their queue in parallel: with money piling up, more of it is put to work at once.
		var perFactory = context.Info.QueuedUnitsPerFactory + Math.Max(0, context.Spendable - context.Info.SurplusCash) / Math.Max(1, context.Info.SurplusCash / 2);
		perFactory = Math.Min(perFactory, context.Info.QueuedUnitsPerFactory * 4);

		foreach (var queue in context.Production.UnitQueues())
		{
			if (queue.AllQueued().Count() >= perFactory)
				continue;

			// The most expensive units are usually the strongest, a random pick among them keeps the army mixed.
			// The bot rather waits for the money than fills the army with whatever is cheap right now.
			var options = queue.BuildableItems()
				.Where(info => context.Roles.Is(info, Role.Combat))
				.OrderByDescending(context.Cost)
				.Take(ProductionManager.Choices)
				.ToArray();

			if (options.Length == 0)
				continue;

			// Bots run on the host only and communicate through orders, so local randomness does not desync.
			var unit = options.Random(context.World.LocalRandom);

			if (context.Spendable < context.Cost(unit) + context.Info.CashReserve)
				continue;

			context.Bot.QueueOrder(Order.StartProduction(queue.Actor, unit.Name, 1));
			context.Savings += context.Cost(unit);
		}
	}
}
