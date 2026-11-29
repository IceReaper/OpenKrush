// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Threading;
using OpenRA.Mods.Common.Pathfinder;

namespace OpenRA.Mods.Common.Round4Performance;

public static class PathLayerCleaning
{
	private const int Capacity = 4;

	private static readonly Queue<LayerCleaningState> pending = new Queue<LayerCleaningState>();

	private static readonly WaitCallback run = Run;

	private static int workers;

	public static int ClearedOnWorkers;

	public static int ClearedOnMain;

	public static int LastWorkerThread;

	public static CellLayer<CellInfo> Get(LayerCleaningState state, Map map)
	{
		CellLayer<CellInfo> cellLayer = null;
		lock (state)
		{
			state.Leased++;
			state.HighWater = Math.Max(state.HighWater, state.Leased);
			if (state.Ready.Count > 0)
			{
				return state.Ready.Pop();
			}
			if (state.Dirty.Count > 0)
			{
				cellLayer = state.Dirty.Pop();
			}
		}
		if (cellLayer == null)
		{
			return new CellLayer<CellInfo>(map);
		}
		cellLayer.Clear();
		ClearedOnMain++;
		return cellLayer;
	}

	public static void Return(LayerCleaningState state, CellLayer<CellInfo> layer)
	{
		bool flag = false;
		lock (state)
		{
			state.Leased--;
			if (state.Ready.Count + state.Dirty.Count + state.Cleaning >= 4)
			{
				return;
			}
			state.Dirty.Push(layer);
			if (state.Background && Environment.ProcessorCount > 1 && !state.Queued && state.Ready.Count + state.Dirty.Count > Math.Min(4, state.HighWater))
			{
				state.Queued = true;
				flag = true;
			}
		}
		if (flag)
		{
			Queue(state);
		}
	}

	private static void Queue(LayerCleaningState state)
	{
		lock (pending)
		{
			pending.Enqueue(state);
			int num = Math.Min(Math.Max(0, Environment.ProcessorCount - 1), pending.Count);
			while (workers < num)
			{
				workers++;
				ThreadPool.QueueUserWorkItem(run);
			}
		}
	}

	private static void Run(object ignored)
	{
		while (true)
		{
			LayerCleaningState layerCleaningState;
			lock (pending)
			{
				if (pending.Count == 0)
				{
					workers--;
					break;
				}
				layerCleaningState = pending.Dequeue();
			}
			CellLayer<CellInfo> cellLayer;
			lock (layerCleaningState)
			{
				layerCleaningState.Queued = false;
				if (layerCleaningState.Dirty.Count == 0 || layerCleaningState.Ready.Count + layerCleaningState.Dirty.Count <= Math.Min(4, layerCleaningState.HighWater))
				{
					continue;
				}
				cellLayer = layerCleaningState.Dirty.Pop();
				layerCleaningState.Cleaning++;
				goto IL_00bb;
			}
			IL_00bb:
			cellLayer.Clear();
			LastWorkerThread = Environment.CurrentManagedThreadId;
			Interlocked.Increment(ref ClearedOnWorkers);
			bool flag = false;
			lock (layerCleaningState)
			{
				layerCleaningState.Cleaning--;
				if (layerCleaningState.Owner.TryGetTarget(out var _))
				{
					layerCleaningState.Ready.Push(cellLayer);
				}
				if (layerCleaningState.Dirty.Count > 0 && !layerCleaningState.Queued && layerCleaningState.Ready.Count + layerCleaningState.Dirty.Count > Math.Min(4, layerCleaningState.HighWater))
				{
					layerCleaningState.Queued = true;
					flag = true;
				}
			}
			if (flag)
			{
				Queue(layerCleaningState);
			}
		}
	}
}
