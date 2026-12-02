#region Copyright & License Information

/*
 * Copyright 2007-2026 The OpenKrush Developers (see AUTHORS)
 * This file is part of OpenKrush, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */

#endregion

namespace OpenRA.Mods.OpenKrush.Mechanics.Terrain.Traits;

using JetBrains.Annotations;
using OpenRA.Traits;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[TraitLocation(SystemActors.World | SystemActors.EditorWorld)]
[Desc("Applies the tile attributes of a " + nameof(KrushTerrain) + " tileset: cliffs and blocking tiles stop sight and shots.")]
public class TerrainAttributesInfo : TraitInfo
{
	[Desc("Distance between the points checked along a line of sight or fire.")]
	public readonly WDist Step = new(256);

	[Desc("Actors this high above the terrain see and shoot over everything.")]
	public readonly WDist AirborneHeight = new(512);

	public override object Create(ActorInitializer init)
	{
		return new TerrainAttributes(init.World, this);
	}
}

public class TerrainAttributes
{
	private readonly TerrainAttributesInfo info;
	private readonly Map map;
	private readonly CellLayer<TileAttributes?> cells;

	// The terrain never changes, so what is hidden from a cell is worked out once. Most cells see everything.
	private readonly Dictionary<(CPos Origin, int Range), HashSet<PPos>> hidden = new();

	public TerrainAttributes(World world, TerrainAttributesInfo info)
	{
		this.info = info;
		this.map = world.Map;
		this.cells = new(this.map);

		if (this.map.Rules.TerrainInfo is not KrushTerrain terrain)
			return;

		foreach (var cell in this.map.AllCells)
			this.cells[cell] = terrain.AttributesOf(this.map.Tiles[cell]);
	}

	public TileAttributes? this[CPos cell] => this.map.Contains(cell) ? this.cells[cell] : null;

	public bool IsAirborne(WPos position)
	{
		return this.map.DistanceAboveTerrain(position) >= this.info.AirborneHeight;
	}

	// A cliff stops whatever crosses it uphill, within 45 degrees of the slope: from below the top cannot be seen
	// or hit, from above everything below can. Blocking tiles stop sight and direct fire like a house.
	// The cells of both ends never block: a unit sees the cliff it stands in front of, and the house it shoots at.
	public bool IsBlocked(WPos from, WPos to, bool fullBlocks)
	{
		if (this.IsAirborne(from) || this.IsAirborne(to))
			return false;

		var direction = to - from;
		direction = new(direction.X, direction.Y, 0);
		var length = direction.Length;

		if (length == 0)
			return false;

		var first = this.map.CellContaining(from);
		var last = this.map.CellContaining(to);
		var previous = first;

		for (var travelled = this.info.Step.Length; travelled < length; travelled += this.info.Step.Length)
		{
			var cell = this.map.CellContaining(from + direction * travelled / length);

			if (cell == previous || cell == last)
				continue;

			previous = cell;

			if (this[cell] is not { } attributes)
				continue;

			if (fullBlocks && attributes.Block == TileBlock.Full)
				return true;

			if (attributes.Uphill is { } uphill && TerrainAttributes.WithinCone(direction, uphill))
				return true;
		}

		return false;
	}

	// The cells an actor in the origin cell sees, out of those in its range. Measured from the cell center: close
	// enough for sight, and it makes the result reusable for every actor passing the cell.
	public PPos[] Visible(CPos origin, WDist range, PPos[] cells)
	{
		var key = (origin, range.Length);

		if (!this.hidden.TryGetValue(key, out var hidden))
		{
			var from = this.map.CenterOfCell(origin);
			hidden = new HashSet<PPos>();

			foreach (var cell in Shroud.ProjectedCellsInRange(this.map, from, WDist.Zero, range + WDist.FromCells(1)))
			{
				if (this.IsBlocked(from, this.map.CenterOfCell(new MPos(cell.U, cell.V).ToCPos(this.map)), true))
					hidden.Add(cell);
			}

			this.hidden[key] = hidden;
		}

		return hidden.Count == 0 ? cells : cells.Where(cell => !hidden.Contains(cell)).ToArray();
	}

	// High ground: a cliff close by drops off away from the cell.
	public bool IsAboveCliff(CPos cell, int range)
	{
		foreach (var other in this.map.FindTilesInCircle(cell, range))
		{
			if (this[other]?.Uphill is { } uphill && TerrainAttributes.WithinCone(this.map.CenterOfCell(cell) - this.map.CenterOfCell(other), uphill))
				return true;
		}

		return false;
	}

	// Within 45 degrees: cos >= 1/sqrt(2), squared to stay in integers. Scaled to unit length first, so the
	// products fit.
	private static bool WithinCone(WVec direction, WVec uphill)
	{
		var length = Math.Max(direction.HorizontalLength, 1);
		var x = (long)direction.X * 1024 / length;
		var y = (long)direction.Y * 1024 / length;
		var dot = x * uphill.X + y * uphill.Y;

		return dot > 0 && 2 * dot * dot >= (x * x + y * y) * uphill.HorizontalLengthSquared;
	}
}
