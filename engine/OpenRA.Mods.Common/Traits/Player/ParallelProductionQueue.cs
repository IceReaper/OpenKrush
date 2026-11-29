#region Copyright & License Information
/*
 * Copyright 2007-2021 The OpenRA Developers (see AUTHORS)
 * This file is part of OpenRA, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */
#endregion

using System.Linq;
using System.Collections.Generic;

namespace OpenRA.Mods.Common.Traits
{
	public class ParallelProductionQueueInfo : ProductionQueueInfo
	{
		public override object Create(ActorInitializer init) { return new ParallelProductionQueue(init, init.Self.Owner.PlayerActor, this); }
	}

	public class ParallelProductionQueue : ProductionQueue
	{
		public ParallelProductionQueue(ActorInitializer init, Actor playerActor, ParallelProductionQueueInfo info)
			: base(init, playerActor, info) { }

		protected override void TickInner(Actor self, bool allProductionPaused)
		{
			CancelUnbuildableItems();
			ProductionItem productionItem = null;
			foreach (ProductionItem item in Queue)
			{
				if (!item.Paused)
				{
					productionItem = item;
					break;
				}
			}

			if (productionItem != null)
			{
				int remainingTime = productionItem.RemainingTime;
				productionItem.Tick(playerResources);
				if (productionItem.RemainingTime != remainingTime)
				{
					Round17RotateGroup(productionItem.Item);
				}
			}
		}

		public override bool IsProducing(ProductionItem item)
		{
			return Queue.Contains(item);
		}

		protected override void BeginProduction(ProductionItem item, bool hasPriority)
		{
			// Ignore `hasPriority` as it's not relevant in parallel production context.
			base.BeginProduction(item, false);
		}

		public override int RemainingTimeActual(ProductionItem item)
		{
			var parallelBuilds = Queue.FindAll(i => !i.Paused && !i.Done)
				.GroupBy(i => i.Item)
				.ToList()
				.Count;
			return item.RemainingTimeActual * parallelBuilds;
		}

		private List<ProductionItem> round17Rotation;

		private void Round17RotateGroup(string name)
		{
			List<ProductionItem> queue = Queue;
			if (queue.Count < 2)
			{
				return;
			}

			List<ProductionItem> list = round17Rotation ?? (round17Rotation = new List<ProductionItem>());
			int num = 0;
			try
			{
				for (int i = 0; i < queue.Count; i++)
				{
					ProductionItem productionItem = queue[i];
					if (productionItem.Item == name)
					{
						list.Add(productionItem);
						continue;
					}

					if (num != i)
					{
						queue[num] = productionItem;
					}

					num++;
				}

				foreach (ProductionItem item in list)
				{
					queue[num++] = item;
				}
			}
			finally
			{
				list.Clear();
			}
		}
	}
}
