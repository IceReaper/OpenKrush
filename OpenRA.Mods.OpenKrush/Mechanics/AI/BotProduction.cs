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

namespace OpenRA.Mods.OpenKrush.Mechanics.AI;

using Common.Traits;

// Unit production through the player's queues, paying attention to the money other managers set aside.
public sealed class BotProduction
{
	private readonly BotContext context;

	public BotProduction(BotContext context)
	{
		this.context = context;
	}

	// The cheapest item of the role the bot can build right now, in any of its queues.
	public ActorInfo? Buildable(BotRoles.Role role)
	{
		return this.context.Player.PlayerActor.TraitsImplementing<ProductionQueue>()
			.Concat(this.UnitQueues())
			.Where(queue => queue.Enabled)
			.SelectMany(queue => queue.BuildableItems())
			.Where(info => this.context.Roles.Is(info, role))
			.MinByOrDefault(this.context.Cost);
	}

	// Everything in production or under construction, units and buildings.
	public IEnumerable<ProductionItem> AllQueued()
	{
		return this.context.Player.PlayerActor.TraitsImplementing<ProductionQueue>().Concat(this.UnitQueues()).SelectMany(queue => queue.AllQueued());
	}

	public IEnumerable<ProductionQueue> UnitQueues()
	{
		return this.context.Own.Where(actor => this.context.Roles.Is(actor.Info, BotRoles.Role.Building))
			.SelectMany(actor => actor.TraitsImplementing<ProductionQueue>())
			.Where(queue => queue.Enabled);
	}

	public int Queued(Func<ActorInfo, bool> predicate)
	{
		return this.UnitQueues().SelectMany(queue => queue.AllQueued()).Count(item => predicate(this.context.World.Map.Rules.Actors[item.Item]));
	}

	// Queues one unit matching the predicate in the first factory able to build it. Without the money for it,
	// the price is put on the savings instead.
	public bool TryProduce(Func<ActorInfo, bool> predicate, int reserve)
	{
		foreach (var queue in this.UnitQueues())
		{
			var item = queue.BuildableItems().Where(predicate).MaxByOrDefault(this.context.Cost);

			if (item == null)
				continue;

			if (this.context.Spendable < this.context.Cost(item) + reserve)
			{
				this.context.Savings += this.context.Cost(item);

				return false;
			}

			this.context.Bot.QueueOrder(OpenRA.Order.StartProduction(queue.Actor, item.Name, 1));
			this.context.Savings += this.context.Cost(item);

			return true;
		}

		return false;
	}
}
