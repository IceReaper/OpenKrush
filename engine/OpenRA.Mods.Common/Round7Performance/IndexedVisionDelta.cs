// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using System.Runtime.InteropServices;
using OpenRA.Mods.Common.Round5Performance;
using OpenRA.Traits;

namespace OpenRA.Mods.Common.Round7Performance;

internal sealed class IndexedVisionDelta
{
	private readonly List<int> previous = new List<int>();

	public readonly List<int> Removed = new List<int>();

	public readonly List<int> Added = new List<int>();

	public readonly List<int> Covered = new List<int>();

	public bool Build(Map map, VisionScratch scratch, PPos[] oldCells, PPos[] newCells)
	{
		previous.Clear();
		Removed.Clear();
		Added.Clear();
		Covered.Clear();
		int generation = scratch.Generation;
		ProjectedCellLayer<int> old = scratch.Old;
		ProjectedCellLayer<int> next = scratch.Next;
		PPos[] array = oldCells;
		foreach (PPos pPos in array)
		{
			if (map.Contains(pPos))
			{
				int num = old.Index(pPos);
				if (old[num] == generation)
				{
					return false;
				}
				old[num] = generation;
				previous.Add(num);
			}
		}
		array = newCells;
		foreach (PPos pPos2 in array)
		{
			if (map.Contains(pPos2))
			{
				int num2 = next.Index(pPos2);
				if (next[num2] == generation)
				{
					return false;
				}
				next[num2] = generation;
				Covered.Add(num2);
				if (old[num2] != generation)
				{
					Added.Add(num2);
				}
			}
		}
		foreach (int previou in previous)
		{
			if (next[previou] != generation)
			{
				Removed.Add(previou);
			}
		}
		return true;
	}

	internal void Round14Build(Map map, VisionScratch scratch, [In] ref Round14Coverage last, [In] ref Round14Coverage next)
	{
		previous.Clear();
		Removed.Clear();
		Added.Clear();
		Covered.Clear();
		int generation = scratch.Generation;
		ProjectedCellLayer<int> old = scratch.Old;
		ProjectedCellLayer<int> next2 = scratch.Next;
		int num = 0;
		while (true)
		{
			int num2 = num;
			Round14Coverage round14Coverage = last;
			if (num2 >= round14Coverage.Count)
			{
				break;
			}
			round14Coverage = last;
			PPos pPos = round14Coverage.CellAt(num);
			if (map.Contains(pPos))
			{
				int num3 = old.Index(pPos);
				old[num3] = generation;
				previous.Add(num3);
			}
			num++;
		}
		int num4 = 0;
		while (true)
		{
			int num5 = num4;
			Round14Coverage round14Coverage = next;
			if (num5 >= round14Coverage.Count)
			{
				break;
			}
			round14Coverage = next;
			PPos pPos2 = round14Coverage.CellAt(num4);
			if (map.Contains(pPos2))
			{
				int num6 = next2.Index(pPos2);
				next2[num6] = generation;
				Covered.Add(num6);
				if (old[num6] != generation)
				{
					Added.Add(num6);
				}
			}
			num4++;
		}
		foreach (int previou in previous)
		{
			if (next2[previou] != generation)
			{
				Removed.Add(previou);
			}
		}
	}
}
