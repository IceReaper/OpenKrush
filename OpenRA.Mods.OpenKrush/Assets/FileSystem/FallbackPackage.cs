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

using OpenRA.FileSystem;

// Presents several packages as one, earlier packages winning. The digital releases split one
// index space across a language specific and a neutral archive, resolved in that order.
public sealed class FallbackPackage : IReadOnlyPackage
{
	private readonly IReadOnlyPackage[] packages;

	public string Name { get; }
	public IEnumerable<string> Contents => this.packages.SelectMany(p => p.Contents).Distinct();

	public FallbackPackage(string name, IReadOnlyPackage[] packages)
	{
		this.Name = name;
		this.packages = packages;
	}

	public Stream? GetStream(string filename)
	{
		return this.packages.FirstOrDefault(p => p.Contains(filename))?.GetStream(filename);
	}

	public bool Contains(string filename)
	{
		return this.packages.Any(p => p.Contains(filename));
	}

	public IReadOnlyPackage? OpenPackage(string filename, FileSystem context)
	{
		return this.packages.FirstOrDefault(p => p.Contains(filename))?.OpenPackage(filename, context);
	}

	public void Dispose()
	{
		foreach (var package in this.packages)
			package.Dispose();
	}
}
