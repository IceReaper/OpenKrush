// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using System.Runtime.CompilerServices;
using OpenRA.Mods.Common.Traits;

namespace OpenRA.Mods.Common.ShroudPerformance;

internal static class Round13MovingProjections
{
	private sealed class Cache
	{
		public readonly Entry[] Slots = new Entry[512];
	}

	private struct Entry
	{
		public (WPos, WPos, int, int, int) Key;

		public PPos[] Cells;
	}

	private static readonly ConditionalWeakTable<Map, Cache> ByMap = new ConditionalWeakTable<Map, Cache>();

	internal static bool TryProject(Map map, List<WPos> positions, WDist min, WDist max, int height, out PPos[] cells, AffectsShroud trait, Actor self)
	{
		if (height >= 0 || positions.Count < 1 || positions.Count > 2 || map.Grid.Type != MapGridType.Rectangular || trait.GetType() != typeof(RevealsShroud) || !((RevealsShroud)trait).round7RangeIsUnmodified || self.OccupiesSpace?.GetType() != typeof(Mobile))
		{
			return ProjectionGeometry.TryProject(map, positions, min, max, height, out cells);
		}
		(WPos, WPos, int, int, int) tuple = (positions[0], (positions.Count == 2) ? positions[1] : default(WPos), positions.Count, min.Length, max.Length);
		Entry[] slots = ByMap.GetOrCreateValue(map).Slots;
		ref Entry reference = ref slots[tuple.GetHashCode() & (slots.Length - 1)];
		if (reference.Cells != null && reference.Key.Equals(tuple))
		{
			cells = reference.Cells;
			return true;
		}
		if (!ProjectionGeometry.TryProject(map, positions, min, max, height, out cells))
		{
			return false;
		}
		if (cells.Length <= 512)
		{
			reference = new Entry
			{
				Key = tuple,
				Cells = cells
			};
		}
		return true;
	}
}
