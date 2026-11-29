// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using OpenRA.Mods.Common.Round7Performance;
using OpenRA.Traits;

namespace OpenRA.Mods.Common.ShroudPerformance;

public static class ProjectionGeometry
{
	private static readonly ConditionalWeakTable<Map, MapGeometry> maps = new ConditionalWeakTable<Map, MapGeometry>();

	private static readonly ConditionalWeakTable<Map, MapGeometry>.CreateValueCallback create = Create;

	private static readonly Queue<GeometryTemplate> pending = new Queue<GeometryTemplate>();

	private static readonly WaitCallback warm = Warm;

	private static int workers;

	public static int Hits;

	public static int Fallbacks;

	public static int Templates;

	public static int Warmed;

	public static int LastWorkerThread;

	private static MapGeometry Create(Map map)
	{
		return new MapGeometry();
	}

	private static void Schedule(GeometryTemplate template)
	{
		int num = Math.Max(0, Environment.ProcessorCount - 1);
		if (num == 0)
		{
			return;
		}
		lock (pending)
		{
			if (pending.Count < 64)
			{
				pending.Enqueue(template);
				int num2 = Math.Min(num, pending.Count);
				while (workers < num2)
				{
					workers++;
					ThreadPool.QueueUserWorkItem(warm);
				}
			}
		}
	}

	private static void Warm(object ignored)
	{
		while (true)
		{
			GeometryTemplate geometryTemplate;
			lock (pending)
			{
				if (pending.Count == 0)
				{
					workers--;
					break;
				}
				geometryTemplate = pending.Dequeue();
			}
			LastWorkerThread = Environment.CurrentManagedThreadId;
			for (int i = 0; i < geometryTemplate.Shapes.Length; i++)
			{
				geometryTemplate.Shape(i);
			}
			Interlocked.Increment(ref Warmed);
		}
	}

	public static bool TryProject(Map map, List<WPos> positions, WDist min, WDist max, int height, out PPos[] cells)
	{
		cells = null;
		if (height >= 0 || map.Grid.Type != MapGridType.Rectangular || positions.Count < 1 || positions.Count > 2)
		{
			Fallbacks++;
			return false;
		}
		WPos other = positions[0];
		if (other.Z != 0)
		{
			Fallbacks++;
			return false;
		}
		CPos cell = map.CellContaining(other);
		if (map.CenterOfCell(cell) != other)
		{
			Fallbacks++;
			return false;
		}
		PPos pPos = (PPos)cell.ToMPos(map);
		int index = 4;
		if (positions.Count == 2)
		{
			WPos other2 = positions[1];
			CPos cell2 = map.CellContaining(other2);
			if (other2.Z != 0 || map.CenterOfCell(cell2) != other2)
			{
				Fallbacks++;
				return false;
			}
			PPos pPos2 = (PPos)cell2.ToMPos(map);
			int num = pPos2.U - pPos.U;
			int num2 = pPos2.V - pPos.V;
			if (num < -1 || num > 1 || num2 < -1 || num2 > 1)
			{
				Fallbacks++;
				return false;
			}
			index = (num + 1) * 3 + num2 + 1;
		}
		MapGeometry value = maps.GetValue(map, create);
		long key = (long)(((ulong)(uint)min.Length << 32) | (uint)max.Length);
		int num3 = (max.Length + 1535) / 1024;
		if (!value.Ranges.TryGetValue(key, out var value2))
		{
			if (value.Ranges.Count >= 32)
			{
				Fallbacks++;
				return false;
			}
			CPos cell3 = new CPos(map.MapSize.X / 2, map.MapSize.Y / 2);
			if (num3 < 0 || cell3.X - num3 < 0 || cell3.Y - num3 < 0 || cell3.X + num3 >= map.MapSize.X || cell3.Y + num3 >= map.MapSize.Y)
			{
				Fallbacks++;
				return false;
			}
			PPos pPos3 = (PPos)cell3.ToMPos(map);
			PPos[] array = Shroud.ProjectedCellsInRange(map, map.CenterOfCell(cell3), min, max, height).ToArray();
			if (array.Length > 4096)
			{
				Fallbacks++;
				return false;
			}
			for (int i = 0; i < array.Length; i++)
			{
				array[i] = new PPos(array[i].U - pPos3.U, array[i].V - pPos3.V);
			}
			value2 = new GeometryTemplate(array);
			value.Ranges.Add(key, value2);
			Templates++;
			Schedule(value2);
		}
		PPos[] array2 = value2.Shape(index);
		cells = new PPos[array2.Length];
		int num4 = num3 + 1;
		bool flag = pPos.U >= num4 && pPos.V >= num4 && pPos.U + num4 < map.MapSize.X && pPos.V + num4 < map.MapSize.Y;
		int num5 = 0;
		for (int j = 0; j < array2.Length; j++)
		{
			PPos pPos4 = new PPos(pPos.U + array2[j].U, pPos.V + array2[j].V);
			if (flag || map.Tiles.Contains(new CPos(pPos4.U, pPos4.V)))
			{
				cells[num5++] = pPos4;
			}
		}
		if (num5 != cells.Length)
		{
			Array.Resize(ref cells, num5);
		}
		Hits++;
		return true;
	}

	internal static bool Round14TryGetCoverage(Map map, MobileFootprint footprint, WDist min, WDist max, out Round14Coverage coverage)
	{
		coverage = default;
		WPos wPos = map.CenterOfCell(footprint.First);
		if (footprint.First.Layer != 0 || wPos.Z != 0 || map.CellContaining(wPos) != footprint.First)
		{
			return false;
		}
		PPos center = (PPos)footprint.First.ToMPos(map);
		int num = (max.Length + 1535) / 1024 + 1;
		if (num < 1 || center.U < num || center.V < num || center.U + num >= map.MapSize.X || center.V + num >= map.MapSize.Y)
		{
			return false;
		}
		int index = 4;
		WPos wPos2 = default;
		if (footprint.HasSecond)
		{
			wPos2 = map.CenterOfCell(footprint.Second);
			PPos pPos = (PPos)footprint.Second.ToMPos(map);
			int num2 = pPos.U - center.U;
			int num3 = pPos.V - center.V;
			if (footprint.Second.Layer != 0 || wPos2.Z != 0 || map.CellContaining(wPos2) != footprint.Second || num2 < -1 || num2 > 1 || num3 < -1 || num3 > 1)
			{
				return false;
			}
			index = (num2 + 1) * 3 + num3 + 1;
		}
		MapGeometry value = maps.GetValue(map, create);
		long key = (long)(((ulong)(uint)min.Length << 32) | (uint)max.Length);
		if (!value.Ranges.TryGetValue(key, out var value2))
		{
			if (value.Ranges.Count >= 32)
			{
				return false;
			}
			List<WPos> list = new List<WPos>(2) { wPos };
			if (footprint.HasSecond)
			{
				list.Add(wPos2);
			}
			if (!TryProject(map, list, min, max, -1, out var _) || !value.Ranges.TryGetValue(key, out value2))
			{
				return false;
			}
		}
		coverage = new Round14Coverage(value2.Shape(index), center);
		return true;
	}
}
