// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using OpenRA.Mods.Common.Pathfinder;

namespace OpenRA.Mods.Common.Round4Performance;

public sealed class LayerCleaningState
{
	public readonly Stack<CellLayer<CellInfo>> Ready = new Stack<CellLayer<CellInfo>>();

	public readonly Stack<CellLayer<CellInfo>> Dirty = new Stack<CellLayer<CellInfo>>();

	internal readonly WeakReference<CellInfoLayerPool> Owner;

	public readonly bool Background;

	public int Cleaning;

	public int Leased;

	public int HighWater;

	public bool Queued;

	internal LayerCleaningState(CellInfoLayerPool owner, Map map)
	{
		Owner = new WeakReference<CellInfoLayerPool>(owner);
		long num = (long)map.MapSize.X * (long)map.MapSize.Y;
		Background = Environment.ProcessorCount > 1 && num >= 32768 && num <= 262144;
		if (Background)
		{
			for (int i = 0; i < 4; i++)
			{
				Ready.Push(new CellLayer<CellInfo>(map));
			}
		}
	}
}
