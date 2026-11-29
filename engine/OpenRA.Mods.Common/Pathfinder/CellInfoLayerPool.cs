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

using System;
using System.Collections.Generic;
using OpenRA.Mods.Common.Round4Performance;

namespace OpenRA.Mods.Common.Pathfinder
{
	sealed class CellInfoLayerPool
	{
		const int MaxPoolSize = 4;
		readonly Stack<CellLayer<CellInfo>> pool = new Stack<CellLayer<CellInfo>>(MaxPoolSize);
		readonly Map map;

		public CellInfoLayerPool(Map map)
		{
			this.map = map;
		}

		public PooledCellInfoLayer Get()
		{
			return new PooledCellInfoLayer(this);
		}

		private CellLayer<CellInfo> GetLayer()
		{
			if (round4Policy == 0)
			{
				long num = (long)map.MapSize.X * (long)map.MapSize.Y;
				round4Policy = ((Environment.ProcessorCount <= 1 || num < 32768 || num > 262144) ? 1 : 2);
			}

			if (round4Policy == 1)
			{
				return GetLayerSerial();
			}

			if (round4State == null)
			{
				round4State = new LayerCleaningState(this, map);
			}

			return PathLayerCleaning.Get(round4State, map);
		}

		private void ReturnLayer(CellLayer<CellInfo> layer)
		{
			if (round4Policy == 1)
			{
				ReturnLayerSerial(layer);
			}
			else
			{
				PathLayerCleaning.Return(round4State, layer);
			}
		}

		public class PooledCellInfoLayer : IDisposable
		{
			CellInfoLayerPool layerPool;
			List<CellLayer<CellInfo>> layers = new List<CellLayer<CellInfo>>();

			public PooledCellInfoLayer(CellInfoLayerPool layerPool)
			{
				this.layerPool = layerPool;
			}

			public CellLayer<CellInfo> GetLayer()
			{
				var layer = layerPool.GetLayer();
				layers.Add(layer);
				return layer;
			}

			public void Dispose()
			{
				if (layerPool != null)
					foreach (var layer in layers)
						layerPool.ReturnLayer(layer);

				layers = null;
				layerPool = null;
			}
		}

		private LayerCleaningState round4State;

		private int round4Policy;

		private Stack<Round16SearchBuffer> round16Buffers;

		private CellLayer<CellInfo> GetLayerSerial()
		{
			CellLayer<CellInfo> cellLayer = null;
			lock (pool)
			{
				if (pool.Count > 0)
				{
					cellLayer = pool.Pop();
				}
			}

			if (cellLayer == null)
			{
				cellLayer = new CellLayer<CellInfo>(map);
			}
			else
			{
				cellLayer.Clear();
			}

			return cellLayer;
		}

		private void ReturnLayerSerial(CellLayer<CellInfo> layer)
		{
			lock (pool)
			{
				if (pool.Count < 4)
				{
					pool.Push(layer);
				}
			}
		}

		internal Round16SearchBuffer Round16Rent()
		{
			Round16SearchBuffer result;
			lock (pool)
			{
				if (!(round16Buffers ?? (round16Buffers = new Stack<Round16SearchBuffer>())).TryPop(out result))
				{
					result = new Round16SearchBuffer(map.MapSize.X, map.MapSize.Y);
				}
			}

			result.StartSearch();
			return result;
		}

		internal void Round16Return(Round16SearchBuffer buffer)
		{
			lock (pool)
			{
				round16Buffers.Push(buffer);
			}
		}
	}
}
