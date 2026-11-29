// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using OpenRA.Mods.Common.Round7Performance;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Common.ShroudPerformance;

public static class ShroudProjectionPerformance
{
	private static readonly ConditionalWeakTable<AffectsShroud, ProjectionState> states = new ConditionalWeakTable<AffectsShroud, ProjectionState>();

	private static readonly ConditionalWeakTable<AffectsShroud, ProjectionState>.CreateValueCallback create = Create;

	private static readonly PPos[] empty = Array.Empty<PPos>();

	private static ProjectionState Create(AffectsShroud trait)
	{
		return new ProjectionState();
	}

	public static PPos[] ProjectedCells(AffectsShroud trait, Actor self, AffectsShroudInfo info)
	{
		Map map = self.World.Map;
		WDist minRange = info.MinRange;
		WDist range = trait.Range;
		if (range <= minRange)
		{
			return empty;
		}
		if (info.Type != VisibilityType.Footprint)
		{
			WPos a = self.CenterPosition;
			if (info.Type == VisibilityType.GroundPosition)
			{
				a -= ILSpyHelper_AsRefReadOnly(new WVec(WDist.Zero, WDist.Zero, map.DistanceAboveTerrain(a)));
			}
			return Shroud.ProjectedCellsInRange(map, a, minRange, range, info.MaxHeightDelta).ToArray();
		}
		ProjectionState value = states.GetValue(trait, create);
		List<WPos> current = value.Current;
		current.Clear();
		IOccupySpace occupiesSpace = self.OccupiesSpace;
		if (MobileFootprint.TryRead(occupiesSpace, out var cells))
		{
			current.Add(map.CenterOfCell(cells.First));
			if (cells.HasSecond)
			{
				current.Add(map.CenterOfCell(cells.Second));
			}
		}
		else
		{
			(CPos, SubCell)[] array = occupiesSpace.OccupiedCells();
			for (int i = 0; i < array.Length; i++)
			{
				(CPos, SubCell) tuple = array[i];
				current.Add(map.CenterOfCell(tuple.Item1));
			}
		}
		bool flag = info.MaxHeightDelta < 0 && value.HeightDelta == info.MaxHeightDelta && value.Cells != null && value.Map == map && value.Min == minRange && value.Max == range && current.Count == value.Previous.Count;
		int num = 0;
		while (flag && num < current.Count)
		{
			flag = current[num] == value.Previous[num];
			num++;
		}
		if (flag)
		{
			return value.Cells;
		}
		if (!Round13MovingProjections.TryProject(map, current, minRange, range, info.MaxHeightDelta, out var cells2, trait, self))
		{
			value.Union.Clear();
			foreach (WPos item in current)
			{
				value.Union.UnionWith(Shroud.ProjectedCellsInRange(map, item, minRange, range, info.MaxHeightDelta));
			}
			cells2 = value.Union.ToArray();
		}
		value.Cells = cells2;
		value.Map = map;
		value.Min = minRange;
		value.Max = range;
		value.HeightDelta = info.MaxHeightDelta;
		value.Current = value.Previous;
		value.Previous = current;
		return cells2;
		static ref readonly T ILSpyHelper_AsRefReadOnly<T>(in T temp)
		{
			//ILSpy generated this function to help ensure overload resolution can pick the overload using 'in'
			return ref temp;
		}
	}

	public static bool SkipUnchangedUpdate(AffectsShroud trait, Actor self, AffectsShroudInfo info)
	{
		PPos[] coverage;
		return CheckUpdateCoverage(trait, self, info, out coverage);
	}

	public static bool CheckUpdateCoverage(AffectsShroud trait, Actor self, AffectsShroudInfo info, out PPos[] coverage)
	{
		coverage = null;
		if (trait.GetType() != typeof(RevealsShroud) || info.Type != VisibilityType.Footprint || info.MaxHeightDelta >= 0)
		{
			return false;
		}
		PPos[] array = ProjectedCells(trait, self, info);
		if (((RevealsShroud)trait).round7RangeIsUnmodified && self.OccupiesSpace?.GetType() == typeof(Mobile))
		{
			coverage = array;
		}
		ProjectionState value = states.GetValue(trait, create);
		Player[] players = self.World.Players;
		bool result = value.Applied == array && value.Owner == self.Owner && value.Players == players;
		if (value.Relationships == null || value.Relationships.Length != players.Length)
		{
			value.Relationships = new PlayerRelationship[players.Length];
			result = false;
		}
		for (int i = 0; i < players.Length; i++)
		{
			PlayerRelationship playerRelationship = self.Owner.RelationshipWith(players[i]);
			if (playerRelationship != value.Relationships[i])
			{
				result = false;
			}
			value.Relationships[i] = playerRelationship;
		}
		value.Owner = self.Owner;
		value.Players = players;
		value.Applied = array;
		return result;
	}

	internal static void Round14ForgetArrays(AffectsShroud trait)
	{
		states.Remove(trait);
	}
}
