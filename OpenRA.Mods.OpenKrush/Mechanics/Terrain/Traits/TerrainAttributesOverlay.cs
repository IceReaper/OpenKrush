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

using Common.Commands;
using Common.Graphics;
using Common.Traits;
using Graphics;
using JetBrains.Annotations;
using OpenRA.Traits;
using Primitives;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[TraitLocation(SystemActors.World | SystemActors.EditorWorld)]
[Desc("Debug overlay showing the tile attributes of a " + nameof(KrushTerrain) + " tileset. Toggled with a chat command, ",
	"and in the map editor with its overlay dropdown, shown there by default.")]
public class TerrainAttributesOverlayInfo : TraitInfo<TerrainAttributesOverlay>
{
	public readonly Color CliffColor = Color.Yellow;
	public readonly Color MovementColor = Color.Orange;
	public readonly Color FullColor = Color.Red;
}

public class TerrainAttributesOverlay : IRenderAnnotations, IWorldLoaded, IChatCommand, IMapEditorOverlay
{
	private const string CommandName = "terrain-attributes";

	[FluentReference]
	private const string CommandDescription = "description-terrain-attributes-overlay";

	[FluentReference]
	private const string EditorLabel = "checkbox-editor-overlay-terrain-attributes";

	public bool Enabled { get; set; }

	string IMapEditorOverlay.Label => TerrainAttributesOverlay.EditorLabel;

	void IWorldLoaded.WorldLoaded(World w, WorldRenderer wr)
	{
		// The editor has no chat, and the overlay is what shows the attributes the placed tiles bring along.
		this.Enabled = w.Type == WorldType.Editor;

		var console = w.WorldActor.TraitOrDefault<ChatCommands>();
		var help = w.WorldActor.TraitOrDefault<HelpCommand>();

		if (console == null || help == null)
			return;

		console.RegisterCommand(TerrainAttributesOverlay.CommandName, this);
		help.RegisterHelp(TerrainAttributesOverlay.CommandName, TerrainAttributesOverlay.CommandDescription);
	}

	void IChatCommand.InvokeCommand(string name, string arg)
	{
		if (name == TerrainAttributesOverlay.CommandName)
			this.Enabled ^= true;
	}

	IEnumerable<IRenderable> IRenderAnnotations.RenderAnnotations(Actor self, WorldRenderer wr)
	{
		if (!this.Enabled || wr.World.Map.Rules.TerrainInfo is not KrushTerrain terrain)
			yield break;

		var info = self.Info.TraitInfo<TerrainAttributesOverlayInfo>();
		var map = wr.World.Map;

		foreach (var uv in wr.Viewport.AllVisibleCells.CandidateMapCoords)
		{
			if (!map.Tiles.Contains(uv) || self.World.ShroudObscures(uv))
				continue;

			// Read from the tiles, so the editor shows changes right away.
			if (terrain.AttributesOf(map.Tiles[uv]) is not { } attributes)
				continue;

			var center = map.CenterOfCell(uv.ToCPos(map));

			if (attributes.Block != TileBlock.None)
			{
				var color = attributes.Block == TileBlock.Full ? info.FullColor : info.MovementColor;
				var corners = new[] { new WVec(-448, -448, 0), new WVec(448, -448, 0), new WVec(448, 448, 0), new WVec(-448, 448, 0) };

				for (var i = 0; i < corners.Length; i++)
					yield return new LineAnnotationRenderable(center + corners[i], center + corners[(i + 1) % corners.Length], 1, color);

				// A full block is crossed out: nothing gets through.
				if (attributes.Block == TileBlock.Full)
				{
					yield return new LineAnnotationRenderable(center + corners[0], center + corners[2], 1, color);
					yield return new LineAnnotationRenderable(center + corners[1], center + corners[3], 1, color);
				}
			}

			if (attributes.Uphill is not { } uphill)
				continue;

			// An arrow pointing uphill, the way shots and sight are blocked.
			var tip = center + uphill * 384 / 1024;
			var tail = center - uphill * 384 / 1024;
			var side = new WVec(-uphill.Y, uphill.X, 0) * 160 / 1024;
			var back = uphill * 192 / 1024;

			yield return new LineAnnotationRenderable(tail, tip, 1, info.CliffColor);
			yield return new LineAnnotationRenderable(tip, tip - back + side, 1, info.CliffColor);
			yield return new LineAnnotationRenderable(tip, tip - back - side, 1, info.CliffColor);
		}
	}

	bool IRenderAnnotations.SpatiallyPartitionable => false;
}
