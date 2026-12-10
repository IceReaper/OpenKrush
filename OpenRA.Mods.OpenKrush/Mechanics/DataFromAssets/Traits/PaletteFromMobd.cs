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

namespace OpenRA.Mods.OpenKrush.Mechanics.DataFromAssets.Traits;

using Assets.FileFormats;
using Common.Traits;
using FileSystem;
using JetBrains.Annotations;
using OpenRA.Graphics;
using OpenRA.Traits;
using Primitives;
using System.Collections.Immutable;

// TODO see PaletteFromEmbeddedSpritePalette
[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc("Load palette from MOBD file.")]
public class PaletteFromMobdInfo : TraitInfo, IProvidesCursorPaletteInfo, ITilesetSpecificPaletteInfo
{
	[FieldLoader.Require]
	[PaletteDefinition]
	[Desc("Internal palette name")]
	public readonly string Name = "";

	[FieldLoader.Require]
	[Desc("Filename to load")]
	public readonly string Filename = "";

	[PaletteDefinition(true)]
	[Desc("Prefix of the player palettes, with the MOBD's player color indices remapped. None if empty.")]
	public readonly string? PlayerBaseName;

	[PaletteDefinition]
	[Desc("Name of a palette colored like the player palettes, in the color currently picked in the color picker. None if empty.")]
	public readonly string? ColorPickerName;

	public readonly bool AllowModifiers = true;

	[Desc("Only load this palette on maps of this tileset.")]
	public readonly string? Tileset;

	string? ITilesetSpecificPaletteInfo.Tileset => this.Tileset;

	[Desc("The MOBD palette is split into this many rows of equal size, see Row.")]
	public readonly int Rows = 1;

	[Desc("Row of the MOBD palette to use. KKnD2 stores e.g. one row per tileset.")]
	public readonly int Row;

	public override object Create(ActorInitializer init)
	{
		return new PaletteFromMobd(init.World, this);
	}

	string IProvidesCursorPaletteInfo.Palette => this.Name;

	ImmutablePalette IProvidesCursorPaletteInfo.ReadPalette(IReadOnlyFileSystem fileSystem)
	{
		var colors = new uint[Palette.Size];
		var renderFlags = this.ReadRenderFlags(fileSystem);

		if (renderFlags?.Palette == null)
			return new(colors);

		// The base palette carries the player color hue, other rows are used as stored.
		var palette = this.Rows == 1 ? renderFlags.Palette : renderFlags.Colors!;
		var length = palette.Length / this.Rows;
		var start = length * this.Row;

		for (var i = 1; i < Math.Min(colors.Length, length); i++)
			colors[i] = palette[start + i];

		return new(colors);
	}

	public ImmutableArray<int> ReadPlayerColorIndices(IReadOnlyFileSystem fileSystem)
	{
		return this.ReadRenderFlags(fileSystem)?.PlayerColorIndices ?? ImmutableArray<int>.Empty;
	}

	// All frames of a MOBD share one palette.
	private MobdRenderFlags? ReadRenderFlags(IReadOnlyFileSystem fileSystem)
	{
		if (fileSystem.Open(this.Filename) is not SegmentStream segmentStream)
			return null;

		// MOBD offsets count from the start of the containing archive.
		segmentStream.BaseStream.Position = segmentStream.BaseOffset;
		var mobd = new Mobd(segmentStream.BaseStream, false);

		return mobd.RotationalAnimations.Concat(mobd.SimpleAnimations).SelectMany(animation => animation.Frames).FirstOrDefault()?.RenderFlags;
	}
}

// The player color indices keep the saturation and brightness of the original faction color, only their hue changes.
// Unlike the engine's PlayerColorRemap, only the hue is replaced: KKnD2 marks barely tinted pixels as player color too,
// and taking the player color's saturation would paint those fully.
public class MobdPlayerColorRemap : IPaletteRemap
{
	private readonly ImmutableArray<int> remapIndices;
	private readonly float hue;

	public MobdPlayerColorRemap(ImmutableArray<int> remapIndices, Color color)
	{
		this.remapIndices = remapIndices;
		this.hue = color.ToAhsv().H;
	}

	public Color GetRemappedColor(Color original, int index)
	{
		if (!this.remapIndices.Contains(index))
			return original;

		var (alpha, _, saturation, value) = original.ToAhsv();

		return Color.FromAhsv(alpha, this.hue, saturation, value);
	}
}

public class PaletteFromMobd : ILoadsPalettes, ILoadsPlayerPalettes, IProvidesAssetBrowserPalettes, ITickRender
{
	private readonly World world;
	private readonly PaletteFromMobdInfo info;
	private ImmutableArray<int>? playerColorIndices;
	private Color colorPickerColor;
	private Color preferredColor = Game.Settings.Player.Color;

	public PaletteFromMobd(World world, PaletteFromMobdInfo info)
	{
		this.world = world;
		this.info = info;

		if (info.ColorPickerName == null)
			return;

		// The color picker reports to the default mod rules' instance only.
		var colorManager = Game.ModData.DefaultRules.Actors[SystemActors.World].TraitInfo<IColorPickerManagerInfo>();
		colorManager.OnColorPickerColorUpdate += color => this.preferredColor = color;
	}

	public void LoadPalettes(WorldRenderer wr)
	{
		if (this.info.Tileset != null && !string.Equals(this.info.Tileset, this.world.Map.Tileset, StringComparison.OrdinalIgnoreCase))
			return;

		wr.AddPalette(this.info.Name, ((IProvidesCursorPaletteInfo)this.info).ReadPalette(this.world.Map), this.info.AllowModifiers);

		if (this.info.ColorPickerName == null)
			return;

		this.colorPickerColor = this.preferredColor;
		wr.AddPalette(this.info.ColorPickerName, this.ColorPickerPalette(wr), this.info.AllowModifiers);
	}

	void ITickRender.TickRender(WorldRenderer wr, Actor self)
	{
		if (this.info.ColorPickerName == null || this.colorPickerColor == this.preferredColor)
			return;

		this.colorPickerColor = this.preferredColor;
		wr.ReplacePalette(this.info.ColorPickerName, this.ColorPickerPalette(wr));
	}

	private ImmutablePalette ColorPickerPalette(WorldRenderer wr)
	{
		this.playerColorIndices ??= this.info.ReadPlayerColorIndices(this.world.Map);

		return new(wr.Palette(this.info.Name).Palette, new MobdPlayerColorRemap(this.playerColorIndices.Value, this.colorPickerColor));
	}

	public void LoadPlayerPalettes(WorldRenderer wr, string playerName, Color color, bool replaceExisting)
	{
		if (string.IsNullOrEmpty(this.info.PlayerBaseName))
			return;

		this.playerColorIndices ??= this.info.ReadPlayerColorIndices(this.world.Map);
		var palette = new ImmutablePalette(wr.Palette(this.info.Name).Palette, new MobdPlayerColorRemap(this.playerColorIndices.Value, color));
		wr.AddPalette(this.info.PlayerBaseName + playerName, palette, this.info.AllowModifiers, replaceExisting);
	}

	public IEnumerable<string> PaletteNames
	{
		get
		{
			yield return this.info.Name;
		}
	}
}
