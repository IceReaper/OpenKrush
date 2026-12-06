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

namespace OpenRA.Mods.OpenKrush.Mechanics.DataFromAssets.Graphics;

using Assets.SpriteLoaders;
using Common.Graphics;
using Common.SpriteLoaders;
using JetBrains.Annotations;
using OpenRA.Graphics;
using Primitives;
using System.Runtime.CompilerServices;

public class Offset
{
	public readonly int Id;
	public readonly int X;
	public readonly int Y;

	public Offset(int id, int x, int y)
	{
		this.Id = id;
		this.X = x;
		this.Y = y;
	}
}

public class EmbeddedSpriteOffsets
{
	public readonly Dictionary<int, Offset[]> FrameOffsets;

	public EmbeddedSpriteOffsets(Dictionary<int, Offset[]> frameOffsets)
	{
		this.FrameOffsets = frameOffsets;
	}
}

[UsedImplicitly]
public class OffsetsSpriteSequenceLoader : DefaultSpriteSequenceLoader
{
	// SpriteCache discards loader metadata, so the offsets are parsed separately. Cached per file because many sequences
	// share one sprite file, and per SpriteCache because a map's files may shadow the mod's under the same name.
	private readonly ConditionalWeakTable<SpriteCache, Dictionary<string, TypeDictionary?>> metadataCaches = new();

	public override ISpriteSequence CreateSequence(
		ModData modData,
		string tileset,
		SpriteCache cache,
		string image,
		string sequence,
		MiniYaml data,
		MiniYaml defaults
	)
	{
		return new OffsetsSpriteSequence(cache, this, image, sequence, data, defaults);
	}

	public TypeDictionary? GetMetadata(ModData modData, SpriteCache cache, string filename)
	{
		var metadataCache = this.metadataCaches.GetOrCreateValue(cache);

		if (!metadataCache.TryGetValue(filename, out var metadata))
		{
			// The SpriteCache already decodes the images, so for MOBDs only the headers are read here.
			if (filename.EndsWith(".mobd") && cache.FileSystem.Open(filename) is SegmentStream segmentStream)
			{
				using (segmentStream)
					metadata = MobdLoader.ReadMetadata(segmentStream, filename);
			}
			else
				FrameLoader.GetFrames(cache.FileSystem, filename, modData.SpriteLoaders, out metadata);

			metadataCache.Add(filename, metadata);
		}

		return metadata;
	}
}

public sealed class OffsetsSpriteSequence : DefaultSpriteSequence
{
	public readonly Dictionary<Sprite, Offset[]> EmbeddedOffsets = new();

	private TypeDictionary? metadata;

	public OffsetsSpriteSequence(SpriteCache cache, ISpriteSequenceLoader loader, string image, string sequence, MiniYaml data, MiniYaml defaults)
		: base(cache, loader, image, sequence, data, defaults)
	{
	}

	public override void ReserveSprites(ModData modData, string tileset, SpriteCache cache, MiniYaml data, MiniYaml defaults)
	{
		base.ReserveSprites(modData, tileset, cache, data, defaults);

		var filename = DefaultSpriteSequence.LoadField(DefaultSpriteSequence.Filename, data, defaults);

		if (filename != null && (filename.EndsWith(".mobd") || filename.EndsWith(".png")))
			this.metadata = ((OffsetsSpriteSequenceLoader)this.Loader).GetMetadata(modData, cache, filename);
	}

	// Offsets are stored per frame of the source file. The engine keeps only the frames a sequence uses, reordered
	// by facing, so each sprite is mapped back to its source frame before looking up its offsets.
	public override void ResolveSprites(SpriteCache cache)
	{
		base.ResolveSprites(cache);

		if (this.metadata == null)
			return;

		var sourceFrames = this.SourceFrames();
		var offsets = this.metadata.GetOrDefault<EmbeddedSpriteOffsets>();

		if (offsets?.FrameOffsets != null)
		{
			for (var i = 0; i < this.sprites.Length; i++)
			{
				if (this.sprites[i] != null && offsets.FrameOffsets.TryGetValue(sourceFrames[i], out var frameOffsets))
					this.EmbeddedOffsets.TryAdd(this.sprites[i], frameOffsets);
			}
		}

		var pngMetadata = this.metadata.GetOrDefault<PngSheetMetadata>();

		if (pngMetadata != null)
		{
			for (var i = 0; i < this.sprites.Length; i++)
			{
				if (this.sprites[i] == null || !pngMetadata.Metadata.TryGetValue($"Offsets[{sourceFrames[i]}]", out var value))
					continue;

				var convertOffsets = new Func<string[], Offset>(data => new(int.Parse(data[0]), int.Parse(data[1]), int.Parse(data[2])));
				this.EmbeddedOffsets.TryAdd(this.sprites[i], value.Split('|').Select(t => t.Split(',')).Select(convertOffsets).ToArray());
			}
		}

		this.metadata = null;
	}

	// Repeats the frame selection of DefaultSpriteSequence.ResolveSprites, which does not expose it.
	private List<int> SourceFrames()
	{
		// A reversing sequence has its length doubled minus the two turning frames at this point.
		var length = this.reverses ? (this.length!.Value + 2) / 2 : this.length!.Value;
		var index = DefaultSpriteSequence.CalculateFrameIndices(this.start, length, this.stride ?? length, this.facings, default, this.transpose, this.reverseFacings, -1);

		if (this.reverses)
			index = index.AddRange(index.Skip(1).Take(length - 2).Reverse());

		// Explicitly listed frames are loaded in that order, so indices point into that list.
		var frames = this.spritesToLoad.Count == 1 ? this.spritesToLoad[0].Frames : default;

		return frames.IsDefault ? index.ToList() : index.Select(frame => frames[frame]).ToList();
	}
}
