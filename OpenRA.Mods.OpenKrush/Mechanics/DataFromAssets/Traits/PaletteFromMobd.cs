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
public class PaletteFromMobdInfo : TraitInfo, IProvidesCursorPaletteInfo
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

	public readonly bool AllowModifiers = true;

	public override object Create(ActorInitializer init)
	{
		return new PaletteFromMobd(init.World, this);
	}

	string IProvidesCursorPaletteInfo.Palette => this.Name;

	ImmutablePalette IProvidesCursorPaletteInfo.ReadPalette(IReadOnlyFileSystem fileSystem)
	{
		var colors = new uint[Palette.Size];
		var palette = this.ReadRenderFlags(fileSystem)?.Palette;

		if (palette == null)
			return new(colors);

		for (var i = 1; i < Math.Min(colors.Length, palette.Length); i++)
			colors[i] = palette[i];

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

public class PaletteFromMobd : ILoadsPalettes, ILoadsPlayerPalettes, IProvidesAssetBrowserPalettes
{
	private readonly World world;
	private readonly PaletteFromMobdInfo info;
	private ImmutableArray<int>? playerColorIndices;

	public PaletteFromMobd(World world, PaletteFromMobdInfo info)
	{
		this.world = world;
		this.info = info;
	}

	public void LoadPalettes(WorldRenderer wr)
	{
		wr.AddPalette(this.info.Name, ((IProvidesCursorPaletteInfo)this.info).ReadPalette(this.world.Map), this.info.AllowModifiers);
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
