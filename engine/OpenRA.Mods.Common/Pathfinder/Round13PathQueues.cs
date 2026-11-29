// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using System.Threading;
using OpenRA.Primitives;

namespace OpenRA.Mods.Common.Pathfinder;

internal static class Round13PathQueues
{
	private static readonly ThreadLocal<Stack<PriorityQueue<GraphConnection>>> Pools = new ThreadLocal<Stack<PriorityQueue<GraphConnection>>>(CreatePool);

	private static Stack<PriorityQueue<GraphConnection>> CreatePool()
	{
		return new Stack<PriorityQueue<GraphConnection>>(2);
	}

	internal static PriorityQueue<GraphConnection> Rent(IComparer<GraphConnection> comparer)
	{
		if (comparer == GraphConnection.ConnectionCostComparer && Pools.Value.TryPop(out var result))
		{
			return result;
		}
		return new PriorityQueue<GraphConnection>(comparer);
	}

	internal static void Return(PriorityQueue<GraphConnection> queue)
	{
		Stack<PriorityQueue<GraphConnection>> value = Pools.Value;
		if (value.Count < 2 && queue.Round13ResetForReuse())
		{
			value.Push(queue);
		}
	}
}
