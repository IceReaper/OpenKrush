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

using JetBrains.Annotations;
using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

// The games are detected by their executable only: the digital releases are patched over time,
// so checksums would reject every update.
[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
public class GameInstallation
{
	[Desc("Steam app id of the game.")]
	public readonly string? SteamAppId;

	[Desc("GOG product id of the game.")]
	public readonly string? GogProductId;

	[FieldLoader.Require]
	[Desc("Executable that must exist in the installation directory.")]
	public readonly string Executable = string.Empty;

	public string? Find()
	{
		return this.FindSteam() ?? this.FindGog();
	}

	private string? FindSteam()
	{
		if (this.SteamAppId == null)
			return null;

		foreach (var library in GameInstallation.SteamLibraries())
		{
			var manifestPath = Path.Combine(library, "steamapps", $"appmanifest_{this.SteamAppId}.acf");

			if (!File.Exists(manifestPath))
				continue;

			var installDir = GameInstallation.ParseVdf(manifestPath).FirstOrDefault(e => e.Key == "installdir").Value;

			if (installDir == null)
				continue;

			var path = Path.Combine(library, "steamapps", "common", installDir);

			if (this.IsValid(path))
				return path;
		}

		return null;
	}

	private string? FindGog()
	{
		if (this.GogProductId == null || !RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
			return null;

		foreach (var prefix in new[] { "HKEY_LOCAL_MACHINE\\Software\\", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Wow6432Node\\" })
		{
			if (Registry.GetValue($"{prefix}GOG.com\\Games\\{this.GogProductId}", "path", null) is string path && this.IsValid(path))
				return path;
		}

		return null;
	}

	public bool IsValid(string path)
	{
		return Directory.Exists(path) && Directory.EnumerateFiles(path).Any(f => Path.GetFileName(f).Equals(this.Executable, StringComparison.OrdinalIgnoreCase));
	}

	private static IEnumerable<string> SteamLibraries()
	{
		var roots = new List<string>();
		var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

		if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
		{
			foreach (var prefix in new[] { "HKEY_LOCAL_MACHINE\\Software\\", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Wow6432Node\\" })
			{
				if (Registry.GetValue($"{prefix}Valve\\Steam", "InstallPath", null) is string path)
					roots.Add(path);
			}
		}
		else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
			roots.Add(Path.Combine(home, "Library", "Application Support", "Steam"));
		else
		{
			roots.Add(Path.Combine(home, ".steam", "root"));
			roots.Add(Path.Combine(home, ".local", "share", "Steam"));
			roots.Add(Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", ".steam", "root"));
		}

		var libraries = new List<string>();

		foreach (var root in roots.Where(Directory.Exists))
		{
			libraries.Add(root);

			var libraryFolders = Path.Combine(root, "steamapps", "libraryfolders.vdf");

			if (File.Exists(libraryFolders))
				libraries.AddRange(GameInstallation.ParseVdf(libraryFolders).Where(e => e.Key == "path").Select(e => e.Value.Replace(@"\\", @"\")));
		}

		// ~/.steam/root is usually a symlink to one of the other roots.
		return libraries.Where(Directory.Exists).Select(Path.GetFullPath).Distinct();
	}

	private static IEnumerable<KeyValuePair<string, string>> ParseVdf(string path)
	{
		var regex = new Regex("^\\s*\"(?<key>[^\"]*)\"\\s*\"(?<value>[^\"]*)\"\\s*$");

		return File.ReadAllLines(path)
			.Select(line => regex.Match(line))
			.Where(match => match.Success)
			.Select(match => new KeyValuePair<string, string>(match.Groups["key"].Value, match.Groups["value"].Value))
			.ToArray();
	}
}
