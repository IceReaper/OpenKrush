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

using Assets.FileSystem;
using Common.Widgets;
using JetBrains.Annotations;
using OpenRA.Widgets;

[UsedImplicitly]
public class GameNotFoundLogic : ChromeLogic
{
	[ObjectCreator.UseCtorAttribute]
	public GameNotFoundLogic(Widget widget)
	{
		widget.Get<ButtonWidget>("QUIT_BUTTON").OnClick = Game.Exit;

		var browse = widget.Get<ButtonWidget>("BROWSE_BUTTON");

		if (!FolderDialog.IsAvailable || GameFileSystemLoader.NotFound is not { } notFound)
		{
			browse.IsVisible = () => false;

			return;
		}

		var invalid = false;
		widget.Get("MESSAGE").IsVisible = () => !invalid;
		widget.Get("INVALID").IsVisible = () => invalid;

		var picking = false;
		browse.IsDisabled = () => picking;

		browse.OnClick = () =>
		{
			picking = true;

			FolderDialog.Show(
				path =>
				{
					picking = false;

					if (path == null)
						return;

					if (notFound.Loader.Pick(path))
						Game.InitializeMod(Game.Mods[notFound.Mod], new());
					else
						invalid = true;
				}
			);
		};
	}
}
