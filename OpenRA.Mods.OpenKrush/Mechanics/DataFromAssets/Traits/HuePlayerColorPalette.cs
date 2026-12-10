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

using JetBrains.Annotations;
using OpenRA.Graphics;
using OpenRA.Traits;
using Primitives;
using System.Collections.Immutable;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc("Player palettes recolored like the MOBD player palettes: the remap indices take the player color's hue only.")]
public class HuePlayerColorPaletteInfo : TraitInfo
{
	[PaletteReference]
	[FieldLoader.Require]
	public readonly string BasePalette = "";

	[PaletteDefinition(true)]
	[FieldLoader.Require]
	public readonly string BaseName = "";

	public readonly ImmutableArray<int> RemapIndex = ImmutableArray<int>.Empty;

	public readonly bool AllowModifiers = true;

	public override object Create(ActorInitializer init)
	{
		return new HuePlayerColorPalette(this);
	}
}

public class HuePlayerColorPalette : ILoadsPlayerPalettes
{
	private readonly HuePlayerColorPaletteInfo info;

	public HuePlayerColorPalette(HuePlayerColorPaletteInfo info)
	{
		this.info = info;
	}

	public void LoadPlayerPalettes(WorldRenderer wr, string playerName, Color color, bool replaceExisting)
	{
		var palette = new ImmutablePalette(wr.Palette(this.info.BasePalette).Palette, new MobdPlayerColorRemap(this.info.RemapIndex, color));
		wr.AddPalette(this.info.BaseName + playerName, palette, this.info.AllowModifiers, replaceExisting);
	}
}
