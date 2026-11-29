#region Copyright & License Information

/*
 * Copyright 2007-2021 The OpenKrush Developers (see AUTHORS)
 * This file is part of OpenKrush, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */

#endregion

using System.Security.Cryptography;
namespace OpenRA.Mods.OpenKrush.InstallationFinder;

public class Generation1 : IGeneration
{
	public int SteamAppId => 1292170;
	public int GogAppId => 1207659107;

	public Installation? TryRegister(string path)
	{
		string? text = path;
		var file = InstallationUtils.GetFile(text, "kknd.exe");
		if (file == null)
		{
			text = InstallationUtils.GetDirectory(path, "game");
			if (text == null)
			{
				text = InstallationUtils.GetDirectory(path, "kknd");
				if (text == null)
				{
					return null;
				}
			}

			file = InstallationUtils.GetFile(text, "kknd.exe");
			if (file == null)
			{
				return null;
			}
		}

		Log.Write("debug", "Detected installation: " + path);
		using var executable = File.OpenRead(file);
		string text2 = CryptoUtil.SHA1Hash(executable);
		bool flag = true;
		switch (text2)
		{
			case "38cf6b597e107a55af15ebab755e121a593c61dc":
			case "d18f0ccb4bc4703c109dc74491cef64c5337c08c":
				Log.Write("debug", "=> Krush, Kill 'N' Destroy Xtreme (Steam/GoG, English)");
				break;
			case "6fb10d85739ef63b28831ada4cdfc159a950c5d2":
				Log.Write("debug", "=> Krush, Kill 'N' Destroy Xtreme (Disc, English)");
				break;
			case "024e96860c504b462b24b9237d49bfe8de6eb8e0":
				Log.Write("debug", "=> Krush, Kill 'N' Destroy (Disc, English)");
				flag = false;
				path = text;
				break;
			default:
				if (!HasCompatibleXtremeArchives(path))
				{
					Log.Write("debug", "=> Unsupported game version");
					return null;
				}

				goto case "38cf6b597e107a55af15ebab755e121a593c61dc";
		}

		var directory = InstallationUtils.GetDirectory(path, "levels");
		if (directory == null)
		{
			Log.Write("debug", "=> Missing folder: levels");
			return null;
		}

		var directory2 = InstallationUtils.GetDirectory(path, "fmv");
		if (directory2 == null)
		{
			Log.Write("debug", "=> Missing folder: fmv");
			return null;
		}

		var directory3 = InstallationUtils.GetDirectory(directory, "640");
		if (directory3 == null)
		{
			Log.Write("debug", "=> Missing folder: 640");
			return null;
		}

		IEnumerable<KeyValuePair<string, string>> enumerable = new Dictionary<string, string>
		{
			{
				"sprites.lvl",
				directory3
			},
			{
				"surv.slv",
				directory
			},
			{
				"mute.slv",
				directory
			},
			{
				"mh_fmv.vbc",
				directory2
			},
			{
				"intro.vbc",
				directory2
			}
		}.Concat(flag ? new Dictionary<string, string> { { "surv1.wav", directory }, { "surv2.wav", directory }, { "surv3.wav", directory }, { "surv4.wav", directory }, { "mute1.wav", directory }, { "mute2.wav", directory }, { "mute3.wav", directory }, { "mute4.wav", directory } } : new Dictionary<string, string> { { "surv1.son", directory }, { "surv2.son", directory }, { "surv3.son", directory }, { "mute1.son", directory }, { "mute2.son", directory }, { "mute3.son", directory } });
		Dictionary<string, string> dictionary = new Dictionary<string, string>();
		foreach (var(text5, path2)in enumerable)
		{
			var file2 = InstallationUtils.GetFile(path2, text5);
			if (file2 == null)
			{
				Log.Write("debug", "=> Missing file: " + text5);
				return null;
			}

			dictionary.Add(text5, file2);
		}

		Installation installation = new Installation("gen1", path);
		installation.Music.Add("Survivors 1", installation.GetPath(dictionary["surv1." + (flag ? "wav" : "son")]));
		installation.Music.Add("Survivors 2", installation.GetPath(dictionary["surv2." + (flag ? "wav" : "son")]));
		installation.Music.Add("Survivors 3", installation.GetPath(dictionary["surv3." + (flag ? "wav" : "son")]));
		installation.Music.Add("Evolved 1", installation.GetPath(dictionary["mute1." + (flag ? "wav" : "son")]));
		installation.Music.Add("Evolved 2", installation.GetPath(dictionary["mute2." + (flag ? "wav" : "son")]));
		installation.Music.Add("Evolved 3", installation.GetPath(dictionary["mute3." + (flag ? "wav" : "son")]));
		if (flag)
		{
			installation.Music.Add("Survivors 4", installation.GetPath(dictionary["surv4.wav"]));
			installation.Music.Add("Evolved 4", installation.GetPath(dictionary["mute4.wav"]));
		}

		installation.Packages.Add("gen1_levels", installation.GetPath(directory));
		installation.Packages.Add("gen1_graphics", installation.GetPath(directory3));
		installation.Packages.Add("gen1_fmv", installation.GetPath(directory2));
		foreach (string item in
			from f in Directory.GetFiles(directory).Concat(Directory.GetFiles(directory3))
			where f.EndsWith(".slv", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".lvl", StringComparison.OrdinalIgnoreCase)select f)
		{
			if (!installation.Packages.ContainsValue(item))
			{
				installation.Packages.Add(Path.GetFileName(item).ToLower(), installation.GetPath(item));
			}
		}

		return installation;
	}

	private static bool MatchesArchive(SHA256 sha, string directory, string name, int length, string digest)
	{
		var file = InstallationUtils.GetFile(directory, name);
		if (file == null)
		{
			return false;
		}

		using FileStream fileStream = File.OpenRead(file);
		return fileStream.Length == length && Convert.ToHexString(sha.ComputeHash(fileStream)) == digest;
	}

	private static bool HasCompatibleXtremeArchives(string path)
	{
		var directory = InstallationUtils.GetDirectory(path, "levels");
		if (directory == null)
		{
			return false;
		}

		var directory2 = InstallationUtils.GetDirectory(directory, "640");
		if (directory2 == null)
		{
			return false;
		}

		try
		{
			using SHA256 sha = SHA256.Create();
			if (!MatchesArchive(sha, directory2, "sprites.lvl", 6638263, "DC9E2B8384B4C6F7E59E932D027E3D6DD7D844FB0B15519464A1C8A1C3655545") || !MatchesArchive(sha, directory, "surv.slv", 12239940, "1E8C2F3336E668D78526C49A669D7DFCD7019CC82CBE2AE2C29CB39893BACE3A") || !MatchesArchive(sha, directory, "mute.slv", 12239940, "1E8C2F3336E668D78526C49A669D7DFCD7019CC82CBE2AE2C29CB39893BACE3A"))
			{
				return false;
			}
		}
		catch (IOException)
		{
			return false;
		}
		catch (UnauthorizedAccessException)
		{
			return false;
		}

		Log.Write("debug", "=> Recognized compatible English KKND Xtreme archives");
		return true;
	}
}
