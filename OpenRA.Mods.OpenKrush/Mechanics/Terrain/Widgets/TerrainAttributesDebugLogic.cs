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

namespace OpenRA.Mods.OpenKrush.Mechanics.Terrain.Widgets;

using Common.Widgets;
using JetBrains.Annotations;
using OpenRA.Widgets;
using Traits;

// The debug panel checkbox for the tile attributes overlay, next to the engine's own visualizations.
[UsedImplicitly]
public class TerrainAttributesDebugLogic : ChromeLogic
{
	[ObjectCreator.UseCtor]
	public TerrainAttributesDebugLogic(Widget widget, World world)
	{
		var overlay = world.WorldActor.TraitOrDefault<TerrainAttributesOverlay>();
		var checkbox = widget.GetOrNull<CheckboxWidget>("SHOW_TERRAIN_ATTRIBUTES");

		if (checkbox == null)
			return;

		if (overlay == null)
		{
			checkbox.IsVisible = () => false;

			return;
		}

		checkbox.IsChecked = () => overlay.Enabled;
		checkbox.OnClick = () => overlay.Enabled ^= true;
	}
}
