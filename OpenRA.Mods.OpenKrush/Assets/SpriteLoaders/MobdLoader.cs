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

namespace OpenRA.Mods.OpenKrush.Assets.SpriteLoaders;

using Common.SpriteLoaders;
using FileFormats;
using Graphics;
using JetBrains.Annotations;
using Mechanics.DataFromAssets.Graphics;
using Primitives;
using System.Numerics;

[UsedImplicitly]
public class MobdLoader : ISpriteLoader
{
	// OpenRA needs the same amount of frames per facing, but some original rotational animations lack frames.
	// Keyed by file name and rotational animation index, the number of times their first frame is repeated.
	// TODO add the gen2 ones (Worm projectile, ...).
	private static readonly Dictionary<string, Dictionary<int, int>> MissingFrames = new()
	{
		// Facing 3 of the last group: 8 frames instead of 10.
		{ "Beetle.mobd", new() { { 51, 2 } } },

		// Facings 4 and 5: 8 frames instead of 9.
		{ "Flame.mobd", new() { { 4, 1 }, { 5, 1 } } },

		// Facing 0 of the last group: 10 frames instead of 11.
		{ "Gort.mobd", new() { { 48, 1 } } }
	};

	private class MobdSpriteFrame : ISpriteFrame
	{
		public SpriteFrameType Type => SpriteFrameType.Indexed8;
		public Size Size { get; }
		public Size FrameSize { get; }
		public Vector2 Offset { get; }
		public byte[] Data { get; }

		public bool DisableExportPadding => true;

		public MobdSpriteFrame(MobdFrame mobdFrame)
		{
			var width = mobdFrame.RenderFlags.Image.Width;
			var height = mobdFrame.RenderFlags.Image.Height;
			var x = mobdFrame.OffsetX;
			var y = mobdFrame.OffsetY;

			this.Size = new(width, height);
			this.FrameSize = new(width, height);
			this.Offset = new int2((int)(width / 2 - x), (int)(height / 2 - y)).ToVector2();
			this.Data = mobdFrame.RenderFlags.Image.Pixels;
		}
	}

	public bool TryParseSprite(Stream stream, string filename, out ISpriteFrame[]? frames, out TypeDictionary? metadata)
	{
		if (!filename.EndsWith(".mobd") || stream is not SegmentStream segmentStream)
		{
			metadata = null;
			frames = null;

			return false;
		}

		var mobdFrames = MobdLoader.ReadFrames(segmentStream, filename, true);
		frames = mobdFrames.Select(mobdFrame => (ISpriteFrame)new MobdSpriteFrame(mobdFrame)).ToArray();
		metadata = MobdLoader.Metadata(mobdFrames);

		return true;
	}

	// The metadata of TryParseSprite, without decoding the images.
	public static TypeDictionary ReadMetadata(SegmentStream stream, string filename)
	{
		return MobdLoader.Metadata(MobdLoader.ReadFrames(stream, filename, false));
	}

	// The frames in sprite order: rotational animations padded to equal length, then the simple animations.
	private static List<MobdFrame> ReadFrames(SegmentStream segmentStream, string filename, bool readPixels)
	{
		// MOBD offsets count from the start of the containing archive.
		segmentStream.BaseStream.Position = segmentStream.BaseOffset;
		var mobd = new Mobd(segmentStream.BaseStream, readPixels);
		var frames = new List<MobdFrame>();

		MobdLoader.MissingFrames.TryGetValue(filename[(filename.LastIndexOf('|') + 1)..], out var missingFrames);

		for (var i = 0; i < mobd.RotationalAnimations.Length; i++)
		{
			var animationFrames = mobd.RotationalAnimations[i].Frames.ToList();

			if (missingFrames != null && missingFrames.TryGetValue(i, out var missing))
				animationFrames.InsertRange(1, Enumerable.Repeat(animationFrames[0], missing));

			frames.AddRange(animationFrames);
		}

		frames.AddRange(mobd.SimpleAnimations.SelectMany(mobdAnimation => mobdAnimation.Frames));

		return frames;
	}

	private static TypeDictionary Metadata(List<MobdFrame> frames)
	{
		uint[]? palette = null;
		var points = new Dictionary<int, Offset[]>();

		for (var i = 0; i < frames.Count; i++)
		{
			if (frames[i].Points is { } mobdPoints)
				points.Add(i, mobdPoints.Select(point => new Offset(point.Id, point.X, point.Y)).ToArray());

			if (frames[i].RenderFlags.Palette != null)
				palette = frames[i].RenderFlags.Palette;
		}

		var metadata = new TypeDictionary { new EmbeddedSpriteOffsets(points) };

		if (palette != null)
			metadata.Add(new EmbeddedSpritePalette(palette));

		return metadata;
	}
}
