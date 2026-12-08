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

// Keeps the unit factories busy with the strong combat units, see BotContext.StrongUnits: the stronger, the likelier.
public class ProductionManager : IBotManager
{
	public void Tick(BotContext context)
	{
		if (context.EconomyFirst || context.OwnWith(Role.Combat).Count() >= context.Info.MaximumUnits)
			return;

		// Factories build their queue in parallel: with money piling up, more of it is put to work at once.
		var perFactory = context.Info.QueuedUnitsPerFactory + Math.Max(0, context.Spendable - context.Info.SurplusCash) / Math.Max(1, context.Info.SurplusCash / 2);
		perFactory = Math.Min(perFactory, context.Info.QueuedUnitsPerFactory * 4);

		var queues = context.Production.UnitQueues().ToArray();
		var options = context.StrongUnits.ToArray();

		if (options.Length == 0)
			return;

		foreach (var queue in queues)
		{
			if (queue.AllQueued().Count() >= perFactory)
				continue;

			// The most expensive units are usually the strongest. Each factory draws from the strong units of all
			// factories, weighted by price, and only builds a unit it can build itself: a factory without them waits.
			var unit = ProductionManager.Draw(context, options);

			if (!queue.BuildableItems().Contains(unit))
				continue;

			// The bot rather waits for the money than builds something cheaper instead.
			if (context.Spendable < context.Cost(unit) + context.Info.CashReserve)
				continue;

			context.Bot.QueueOrder(Order.StartProduction(queue.Actor, unit.Name, 1));
			context.Savings += context.Cost(unit);
		}
	}

	// Bots run on the host only and communicate through orders, so local randomness does not desync.
	private static ActorInfo Draw(BotContext context, ActorInfo[] options)
	{
		var roll = context.World.LocalRandom.Next(options.Sum(info => Math.Max(1, context.Cost(info))));

		foreach (var info in options)
		{
			roll -= Math.Max(1, context.Cost(info));

			if (roll < 0)
				return info;
		}

		return options[^1];
	}
}
