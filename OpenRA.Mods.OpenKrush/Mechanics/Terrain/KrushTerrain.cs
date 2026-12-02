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

namespace OpenRA.Mods.OpenKrush.Mechanics.Terrain;

using Common.Terrain;
using FileSystem;

public enum TileBlock
{
	None,

	// Units cannot pass, but shots and sight do, like a car wreck.
	Movement,

	// Like a house: nothing passes, neither units, nor direct fire, nor sight.
	Full
}

// Gameplay attributes of a tileset tile, as KKnD gives them to its terrain.
public sealed record TileAttributes(TileBlock Block, WVec? Uphill);

public class KrushTerrainLoader : ITerrainLoader
{
	public KrushTerrainLoader(ModData modData) { }

	public ITerrainInfo ParseTerrain(IReadOnlyFileSystem fileSystem, string path)
	{
		return new KrushTerrain(fileSystem, path);
	}
}

// The default terrain, with tile attributes read from the templates. A tile in a template gets them as
//   0: Cliff
//       Attributes:
//           Cliff: N
//           Block: Full
// so they belong to the tileset and nobody places them by hand. Cliff names the uphill direction, from the
// foot of the cliff towards its top, as a 16 point compass direction.
public class KrushTerrain : DefaultTerrain
{
	private static readonly string[] Compass = { "N", "NNE", "NE", "ENE", "E", "ESE", "SE", "SSE", "S", "SSW", "SW", "WSW", "W", "WNW", "NW", "NNW" };

	// 1024 * sin of the compass directions, which are 22.5 degrees apart.
	private static readonly int[] Sine = { 0, 392, 724, 946, 1024, 946, 724, 392, 0, -392, -724, -946, -1024, -946, -724, -392 };

	[Desc("Terrain type blocked tiles get, which no locomotor may enter. Their minimap color stays.")]
	public readonly string BlockedTerrainType = "Blocked";

	private readonly Dictionary<(ushort Template, int Index), TileAttributes> attributes = new();

	public KrushTerrain(IReadOnlyFileSystem fileSystem, string filepath)
		: base(fileSystem, filepath)
	{
		var yaml = MiniYaml.FromStream(fileSystem.Open(filepath), filepath).ToDictionary(node => node.Key, node => node.Value);

		foreach (var template in yaml["Templates"].Nodes)
		{
			var id = FieldLoader.GetValue<ushort>("Id", template.Value.NodeWithKey("Id").Value.Value);
			var tiles = template.Value.NodeWithKeyOrDefault("Tiles");

			if (tiles == null)
				continue;

			foreach (var tile in tiles.Value.Nodes)
			{
				var node = tile.Value.NodeWithKeyOrDefault("Attributes");

				if (node == null)
					continue;

				var index = FieldLoader.GetValue<int>("Tiles", tile.Key);
				var block = FieldLoader.GetValue<TileBlock>("Block", node.Value.NodeWithKeyOrDefault("Block")?.Value.Value ?? nameof(TileBlock.None));
				var cliff = node.Value.NodeWithKeyOrDefault("Cliff")?.Value.Value;

				this.attributes[(id, index)] = new(block, cliff == null ? null : KrushTerrain.Direction(cliff, filepath));

				// Movement is handled by the locomotors, which only know terrain types.
				if (block != TileBlock.None)
				{
					var info = this.Templates[id][index];
					info.GetType().GetField(nameof(info.TerrainType))!.SetValue(info, this.GetTerrainIndex(this.BlockedTerrainType));
				}
			}
		}
	}

	public TileAttributes? AttributesOf(TerrainTile tile)
	{
		return this.attributes.TryGetValue((tile.Type, tile.Index), out var attributes) ? attributes : null;
	}

	private static WVec Direction(string compass, string filepath)
	{
		var index = Array.IndexOf(KrushTerrain.Compass, compass.Trim());

		if (index == -1)
			throw new YamlException($"Unknown cliff direction '{compass}' in '{filepath}'.");

		// Clockwise from north, y grows southwards.
		return new WVec(KrushTerrain.Sine[index], -KrushTerrain.Sine[(index + 4) % 16], 0);
	}
}
