// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using OpenRA.Mods.Common.Round7Performance;

namespace OpenRA.Mods.Common.Round5Performance;

public sealed class VisionScratch
{
	public readonly ProjectedCellLayer<int> Old;

	public readonly ProjectedCellLayer<int> Next;

	public int Generation;

	public bool Busy;

	public readonly List<PPos> Removed = new List<PPos>();

	public readonly List<PPos> Added = new List<PPos>();

	private IndexedVisionDelta round7Indices;

	public VisionScratch(Map map)
	{
		Old = new ProjectedCellLayer<int>(map);
		Next = new ProjectedCellLayer<int>(map);
	}

	public void Advance()
	{
		if (Generation == int.MaxValue)
		{
			for (int i = 0; i < Old.MaxIndex; i++)
			{
				Old[i] = 0;
				Next[i] = 0;
			}
			Generation = 0;
		}
		Generation++;
		Removed.Clear();
		Added.Clear();
	}

	internal IndexedVisionDelta IndicesForUpdate()
	{
		return round7Indices ?? (round7Indices = new IndexedVisionDelta());
	}
}
