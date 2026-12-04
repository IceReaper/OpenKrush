#region Copyright & License Information

/*
 * Copyright 2007-2022 The OpenKrush Developers (see AUTHORS)
 * This file is part of OpenKrush, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */

#endregion

namespace OpenRA.Mods.OpenKrush.Mechanics.LineOfFire.Traits;

using Common.Traits;
using JetBrains.Annotations;
using OpenRA.Traits;
using System.Runtime.CompilerServices;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc(
	"Units do not fire through the occupied footprint cells of this building, they move until the way is clear.",
	"Unlike BlocksProjectiles, shots fired anyway pass through."
)]
public class BlocksLineOfFireInfo : ConditionalTraitInfo, Requires<BuildingInfo>
{
	[Desc("Shots above this height pass over the building.")]
	public readonly WDist Height = WDist.FromCells(1);

	public override object Create(ActorInitializer init)
	{
		return new BlocksLineOfFire(init.Self, this);
	}
}

public class BlocksLineOfFire : ConditionalTrait<BlocksLineOfFireInfo>
{
	// Footprints never change: the occupied cells of a building type are worked out once.
	private static readonly ConditionalWeakTable<BuildingInfo, HashSet<CVec>> OccupiedOffsets = new();

	private readonly Building building;

	public BlocksLineOfFire(Actor self, BlocksLineOfFireInfo info)
		: base(info)
	{
		this.building = self.Trait<Building>();
	}

	public bool BlocksLine(Actor self, WPos from, WPos to)
	{
		var map = self.World.Map;
		var length = (to - from).Length;
		var location = this.building.TopLeft;

		var occupied = OccupiedOffsets.GetValue(
			this.building.Info,
			info => info.FootprintTiles(CPos.Zero, FootprintCellType.Occupied)
				.Concat(info.FootprintTiles(CPos.Zero, FootprintCellType.OccupiedUntargetable))
				.Select(cell => cell - CPos.Zero)
				.ToHashSet()
		);

		// Walk the line in steps well below a cell, so no occupied cell is skipped.
		for (var travelled = 0; travelled < length; travelled += 128)
		{
			var pos = from + (to - from) * travelled / length;

			if (occupied.Contains(map.CellContaining(pos) - location) && map.DistanceAboveTerrain(pos) < this.Info.Height)
				return true;
		}

		return false;
	}
}
