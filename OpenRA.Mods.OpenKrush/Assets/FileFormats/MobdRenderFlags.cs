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

namespace OpenRA.Mods.OpenKrush.Assets.FileFormats;

using Primitives;
using System.Collections.Immutable;

public class MobdRenderFlags
{
	public readonly MobdImage Image;
	public readonly uint[]? Palette;

	// All colors of the palette, including rows beyond the first, e.g. one per tileset.
	public readonly uint[]? Colors;

	// The hue all player color indices carry in the base palette: the player palettes replace only the hue.
	public const float PlayerColorHue = 300 / 360f;

	// Indices which take the player color. Empty for MOBDs without player color rows.
	public readonly ImmutableArray<int> PlayerColorIndices = ImmutableArray<int>.Empty;

	public MobdRenderFlags(Stream stream, bool readPixels)
	{
		var type = new string(stream.ReadASCII(4).Reverse().ToArray());
		var flags = stream.ReadUInt32();

		var generation = type switch
		{
			"SPRT" => GameFormat.Gen1,
			"SPNS" => GameFormat.Gen2,
			"SPRC" => GameFormat.Gen2,
			_ => GameFormat.Unknown
		};

		if (generation == GameFormat.Gen2)
		{
			var paletteOffset = stream.ReadUInt32();

			var returnPos = stream.Position;
			stream.Position = paletteOffset;
			stream.ReadUInt32(); // TODO 00 00 00 80
			stream.ReadUInt32(); // TODO 00 00 00 80
			stream.ReadUInt32(); // TODO 00 00 00 80
			var numColors = stream.ReadUInt16();
			this.Palette = new uint[256];

			// The palette holds one row of 256 colors per player color. The first row is the base palette, player
			// colors are remapped from it. The second row changes more than the player color though, e.g. it turns
			// tinted metal grey and swaps the infantry death colors, so only the indices it turns from blue to red
			// take the player color. The transparent index 0 never does.
			var rows = new ushort[numColors];

			for (var i = 0; i < rows.Length; i++)
				rows[i] = stream.ReadUInt16();

			this.Colors = rows.Select(MobdRenderFlags.ToArgb).ToArray();

			for (var i = 0; i < Math.Min(rows.Length, this.Palette.Length); i++)
				this.Palette[i] = MobdRenderFlags.ToArgb(rows[i]);

			if (rows.Length >= 512)
			{
				this.PlayerColorIndices = Enumerable.Range(1, 255)
					.Where(i => MobdRenderFlags.Excess(rows[i], 2) >= MobdRenderFlags.MinPlayerColorExcess && MobdRenderFlags.Excess(rows[256 + i], 0) >= MobdRenderFlags.MinPlayerColorExcess)
					.ToImmutableArray();

				foreach (var i in this.PlayerColorIndices)
				{
					var (_, _, saturation, value) = Color.FromArgb(this.Palette[i]).ToAhsv();
					this.Palette[i] = Color.FromAhsv(MobdRenderFlags.PlayerColorHue, saturation, value).ToArgb();
				}
			}

			stream.Position = returnPos;
		}

		var imageOffset = stream.ReadUInt32();

		stream.Position = imageOffset;
		this.Image = new(stream, flags, generation, readPixels);
	}

	// How far one channel of a 15 bit color exceeds the other two, in 8 bit steps. Many barely tinted highlights and
	// shadows turn from blue to red as well; below this excess they are single stray pixels, not player color areas.
	private const int MinPlayerColorExcess = 32;

	private static int Excess(ushort color16, int channel)
	{
		var argb = MobdRenderFlags.ToArgb(color16);
		int[] rgb = [(int)(argb >> 16) & 0xff, (int)(argb >> 8) & 0xff, (int)argb & 0xff];

		return rgb[channel] - Math.Max(rgb[(channel + 1) % 3], rgb[(channel + 2) % 3]);
	}

	// 15 bit colors, the low bits filled by repeating the high bits so white stays white.
	private static uint ToArgb(ushort color16)
	{
		var r = ((color16 >> 7) & 0xf8) | ((color16 >> 12) & 0x07);
		var g = ((color16 >> 2) & 0xf8) | ((color16 >> 7) & 0x07);
		var b = ((color16 << 3) & 0xf8) | ((color16 >> 2) & 0x07);

		return (uint)((0xff << 24) | (r << 16) | (g << 8) | b);
	}
}
