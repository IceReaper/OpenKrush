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

namespace OpenRA.Mods.OpenKrush.LoadScreens;

using Common.LoadScreens;
using Graphics;
using JetBrains.Annotations;
using OpenRA.FileSystem;
using System.Diagnostics;
using System.Numerics;

[UsedImplicitly]
public class LoadScreen : BlankLoadScreen
{
	private Sheet? sheet;
	private Sprite? logo;

	// The engine calls Display once per loaded sprite frame. Drawing every call makes loading wait for one VSync per
	// frame, so redraw at most 5 times per second, as the engine's SheetLoadScreen does.
	private Stopwatch? lastUpdate;

	public override void Init(Manifest manifest, IReadOnlyFileSystem fileSystem)
	{
		base.Init(manifest, fileSystem);

		this.sheet = new(SheetType.BGRA, fileSystem.Open("uibits/splashscreen.png"));
		this.logo = new(this.sheet, new(0, 0, 640, 480), TextureChannel.RGBA);
	}

	public override void StartGame(Arguments args)
	{
		base.StartGame(args);

		this.sheet?.Dispose();

		this.sheet = new(SheetType.BGRA, this.fileSystem.Open("uibits/loadscreen.png"));
		this.logo = new(this.sheet, new(0, 0, 640, 480), TextureChannel.RGBA);
	}

	public override void Display()
	{
		if (this.lastUpdate is { Elapsed.TotalSeconds: < 0.2 })
			return;

		this.lastUpdate ??= Stopwatch.StartNew();

		var logoPos = new Vector3(Game.Renderer.Resolution.Width / 2 - 320, Game.Renderer.Resolution.Height / 2 - 240, 0);

		Game.Renderer.BeginUI();
		Game.Renderer.RgbaSpriteRenderer.DrawSprite(this.logo, logoPos);
		Game.Renderer.EndFrame(new NullInputHandler());

		this.lastUpdate.Restart();
	}

	protected override void Dispose(bool disposing)
	{
		this.sheet?.Dispose();

		base.Dispose(disposing);
	}
}
