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

namespace OpenRA.Mods.OpenKrush.Assets.FileSystem;

using Common.FileSystem;
using JetBrains.Annotations;
using OpenRA.FileSystem;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc("Loads the game assets straight from an installation of the original game.")]
public class GameFileSystemLoader : IFileSystemLoader, IFileSystemExternalContent
{
	[FieldLoader.Require]
	[Desc("Mod-provided packages. Anything required to display the initial load screen must be listed here.")]
	public readonly Dictionary<string, string> SystemPackages = new();

	[FieldLoader.LoadUsing(nameof(GameFileSystemLoader.LoadInstallation), true)]
	[Desc("How to find the game installation.")]
	public readonly GameInstallation Installation = new();

	[FieldLoader.Require]
	[Desc("Explicit name the installation directory is mounted as.")]
	public readonly string InstallationName = string.Empty;

	[Desc("Packages inside the installation. Prefix with ~ to make them optional.")]
	public readonly Dictionary<string, string> ContentPackages = new();

	[Desc("Packages combined from several packages inside the installation, the first containing a file wins.")]
	public readonly Dictionary<string, string[]> FallbackPackages = new();

	[FieldLoader.Require]
	[Desc("Mod to show when the game installation cannot be found.")]
	public readonly string GameNotFoundMod = string.Empty;

	// The mod whose installation was not found, for the game not found screen to start it again once the player
	// picked the installation by hand. Mod assemblies are loaded once per process, so this survives the mod switch.
	public static (string Mod, GameFileSystemLoader Loader)? NotFound;

	private bool isGameAvailable;

	// Installations picked by hand cover whatever the search misses, like other stores, Wine prefixes or copies.
	private string PickedFile => Path.Combine(Platform.SupportDir, "Installations", this.InstallationName);

	private static object LoadInstallation(MiniYaml yaml)
	{
		return FieldLoader.Load<GameInstallation>(yaml.NodeWithKey(nameof(GameFileSystemLoader.Installation)).Value);
	}

	public void Mount(Manifest manifest, FileSystem fileSystem, ObjectCreator objectCreator)
	{
		foreach (var (name, explicitName) in this.SystemPackages)
			fileSystem.Mount(name, explicitName);

		var picked = File.Exists(this.PickedFile) ? File.ReadAllText(this.PickedFile) : null;
		var path = picked != null && this.Installation.IsValid(picked) ? picked : this.Installation.Find();

		if (path == null)
			return;

		fileSystem.Mount(path, this.InstallationName);

		// A found installation that lacks a required file is no usable installation either.
		try
		{
			foreach (var (name, explicitName) in this.ContentPackages)
				fileSystem.Mount(name, explicitName);

			foreach (var (explicitName, names) in this.FallbackPackages)
				fileSystem.Mount(new FallbackPackage(explicitName, names.Select(fileSystem.OpenPackage).ToArray()), explicitName);
		}
		catch (Exception e)
		{
			Log.Write("debug", $"Game installation at {path} is incomplete: {e}");

			return;
		}

		this.isGameAvailable = true;
	}

	// Remembers the installation if the directory contains the game.
	public bool Pick(string path)
	{
		if (!this.Installation.IsValid(path))
			return false;

		Directory.CreateDirectory(Path.GetDirectoryName(this.PickedFile)!);
		File.WriteAllText(this.PickedFile, path);

		return true;
	}

	bool IFileSystemExternalContent.InstallContentIfRequired(ModData modData)
	{
		if (!this.isGameAvailable)
		{
			GameFileSystemLoader.NotFound = (modData.Manifest.Id, this);
			Game.InitializeMod(Game.Mods[this.GameNotFoundMod], new());
		}

		return !this.isGameAvailable;
	}

	// Managing the content means picking another installation of the game.
	void IFileSystemExternalContent.ManageContent(ModData modData)
	{
		GameFileSystemLoader.NotFound = (modData.Manifest.Id, this);

		// Switching mods disposes the world, which cannot happen inside the input handler.
		Game.RunAfterTick(() => Game.InitializeMod(Game.Mods[this.GameNotFoundMod], new()));
	}
}
