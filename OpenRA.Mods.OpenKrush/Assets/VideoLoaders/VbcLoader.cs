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

namespace OpenRA.Mods.OpenKrush.Assets.VideoLoaders;

using FileFormats;
using JetBrains.Annotations;
using System.Globalization;
using Video;

[UsedImplicitly]
public class VbcLoader : IVideoLoader
{
	public bool TryParseVideo(Stream s, bool useFramePadding, out IVideo? video)
	{
		video = null;

		if (!VbcLoader.IsVbc(s))
			return false;

		// Vbc reads the soundtrack completely while loading.
		using var soundtrack = VbcLoader.OpenSoundtrack(s);
		video = new Vbc(s, soundtrack);

		return true;
	}

	// The digital releases keep audio and subtitles of each video in a per-language folder next to it, for
	// example fmv/en/intro.vbc for fmv/intro.vbc. The system language comes first, English is always there.
	private static Stream? OpenSoundtrack(Stream s)
	{
		if (s is not FileStream file)
			return null;

		var directory = Path.GetDirectoryName(file.Name);

		if (directory == null)
			return null;

		var name = Path.GetFileName(file.Name);

		foreach (var language in new[] { CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, "en" })
		{
			var path = Path.Combine(directory, language, name);

			if (File.Exists(path))
				return File.OpenRead(path);
		}

		return null;
	}

	private static bool IsVbc(Stream s)
	{
		var start = s.Position;

		if (s.ReadASCII(4) != "SIFF")
		{
			s.Position = start;

			return false;
		}

		s.Position = start;

		return true;
	}
}
