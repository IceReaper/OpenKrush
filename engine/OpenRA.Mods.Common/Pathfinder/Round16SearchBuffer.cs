// SPDX-License-Identifier: GPL-3.0-or-later

using System;

namespace OpenRA.Mods.Common.Pathfinder;

internal sealed class Round16SearchBuffer
{
	private struct Entry
	{
		public CellInfo Info;

		public uint Generation;
	}

	private readonly Entry[] entries;

	private readonly int width;

	private readonly int height;

	private uint generation;

	public Round16SearchBuffer(int width, int height)
	{
		this.width = width;
		this.height = height;
		entries = new Entry[checked(width * height)];
	}

	public void StartSearch()
	{
		if (++generation == 0)
		{
			Array.Clear(entries, 0, entries.Length);
			generation = 1u;
		}
	}

	private int Index(CPos cell)
	{
		if (cell.Layer != 0)
		{
			throw new IndexOutOfRangeException();
		}
		return cell.Y * width + cell.X;
	}

	public CellInfo Get(CPos cell)
	{
		ref Entry reference = ref entries[Index(cell)];
		if (reference.Generation != generation)
		{
			return default;
		}
		return reference.Info;
	}

	public void Set(CPos cell, CellInfo info)
	{
		ref Entry reference = ref entries[Index(cell)];
		reference.Info = info;
		reference.Generation = generation;
	}

	public bool IsClosed(CPos cell)
	{
		int x = cell.X;
		int y = cell.Y;
		if ((uint)x >= (uint)width || (uint)y >= (uint)height)
		{
			return false;
		}
		ref Entry reference = ref entries[y * width + x];
		if (reference.Generation == generation)
		{
			return reference.Info.Status == CellStatus.Closed;
		}
		return false;
	}
}
