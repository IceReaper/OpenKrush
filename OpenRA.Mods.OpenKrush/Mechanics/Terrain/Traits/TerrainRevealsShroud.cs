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

using Common.Traits;
using JetBrains.Annotations;
using OpenRA.Traits;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc("Reveals shroud, except behind cliffs looking uphill and behind blocking tiles. See " + nameof(TerrainAttributes) + ".")]
public class TerrainRevealsShroudInfo : RevealsShroudInfo
{
	public override object Create(ActorInitializer init)
	{
		return new TerrainRevealsShroud(this);
	}
}

public class TerrainRevealsShroud : RevealsShroud
{
	private PPos[]? lastCells;
	private PPos[] visibleCells = Array.Empty<PPos>();

	public TerrainRevealsShroud(TerrainRevealsShroudInfo info)
		: base(info) { }

	protected override void AddCellsToPlayerShroud(Actor self, Player p, PPos[] uv)
	{
		// The same cells are handed over for every player: filter them once.
		if (uv != this.lastCells)
		{
			this.lastCells = uv;
			this.visibleCells = this.Visible(self, uv);
		}

		base.AddCellsToPlayerShroud(self, p, this.visibleCells);
	}

	private PPos[] Visible(Actor self, PPos[] uv)
	{
		var terrain = self.World.WorldActor.TraitOrDefault<TerrainAttributes>();

		// Aircraft look over everything.
		if (terrain == null || terrain.IsAirborne(self.CenterPosition))
			return uv;

		return terrain.Visible(self.World.Map.CellContaining(self.CenterPosition), this.Range, uv);
	}
}
