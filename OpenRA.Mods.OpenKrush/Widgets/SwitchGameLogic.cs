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

namespace OpenRA.Mods.OpenKrush.Widgets;

using Common.Widgets;
using JetBrains.Annotations;
using OpenRA.Widgets;

// KKnD and KKnD2 are separate mods, each with its own game installation: the main menu switches between them.
[UsedImplicitly]
public class SwitchGameLogic : ChromeLogic
{
	[FluentReference]
	private const string SwitchToGen1 = "button-switch-game-gen1";

	[FluentReference]
	private const string SwitchToGen2 = "button-switch-game-gen2";

	// TODO offer the switch to KKnD2 again once it is playable: { "openkrush_gen1", ("openkrush_gen2", SwitchToGen2) }.
	private static readonly Dictionary<string, (string Mod, string Label)> OtherGame = new()
	{
		{ "openkrush_gen2", ("openkrush_gen1", SwitchGameLogic.SwitchToGen1) }
	};

	[ObjectCreator.UseCtor]
	public SwitchGameLogic(Widget widget, ModData modData)
	{
		var button = widget.GetOrNull<ButtonWidget>("SWITCH_GAME_BUTTON");

		if (button == null)
			return;

		if (!SwitchGameLogic.OtherGame.TryGetValue(modData.Manifest.Id, out var other) || !Game.Mods.ContainsKey(other.Mod))
		{
			button.IsVisible = () => false;

			return;
		}

		var label = FluentProvider.GetMessage(other.Label);
		button.GetText = () => label;

		// Switching mods disposes the world, which must not happen inside the input handler.
		button.OnClick = () => Game.RunAfterTick(() => Game.InitializeMod(Game.Mods[other.Mod], new()));
	}
}
