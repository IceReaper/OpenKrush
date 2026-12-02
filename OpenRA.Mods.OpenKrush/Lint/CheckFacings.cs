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

namespace OpenRA.Mods.OpenKrush.Lint;

using Common.Lint;
using FileFormats;
using Graphics;
using JetBrains.Annotations;

// The sprite files do not say how many facings an animation has or where they start, so a sequence can easily
// pick the wrong frames. KKnD2 picks facing animations as consecutive animations of the sprite, one turn clockwise
// from north, rounding the heading to 8, 16 or 32 facings (Game_InitMatchState builds those tables).
// Checked on the largest frame of each facing: facing k, mirrored horizontally, looks most like facing count-k, as
// the art is drawn symmetric to the north-south axis. Comparing against the pairings one facing off, instead of a
// fixed threshold, keeps this working for asymmetric art like a bike with a sidecar. A wrong count or start moves the
// best pairing away. Art that reuses a pose for neighbouring facings shifts the pairing by itself and is skipped.
// What this cannot see: a second turn, or a second half repeating the first, which symmetric projectiles do on
// purpose. Those need the animation ids of the original unit and weapon records.
[UsedImplicitly]
public class CheckFacings : ILintSequencesPass
{
	// Below this difference the compared overlaps are too alike to tell, as with round projectiles or asymmetric art.
	// The largest difference of correct sequences is 0.07 (KKnD missile crab), wrong ones start at 0.12.
	private const float Margin = 0.1f;

	// Mirrored frames are not drawn pixel exact around the hotspot: the overlap is the best within this shift.
	private const int ShiftX = 3;
	private const int ShiftY = 2;

	public void Run(Action<string> emitError, Action<string> emitWarning, ModData modData, Ruleset rules, SequenceSet sequences)
	{
		sequences.LoadSprites();

		var dump = Environment.GetEnvironmentVariable("OPENKRUSH_FACINGS_DUMP");

		foreach (var image in sequences.Images)
		foreach (var name in sequences.Sequences(image))
		{
			var sequence = sequences.GetSequence(image, name);
			var facings = Math.Abs(sequence.Facings);

			if (facings < 4)
				continue;

			// Animations may start small, like a muzzle flash: the largest frame shows the most of the facing.
			var frame = Enumerable.Range(0, sequence.Length).MaxBy(f => CheckFacings.Mask(sequence.GetSprite(f, WAngle.Zero), false).Count);

			HashSet<int2>[] Masks(bool mirror) => Enumerable.Range(0, facings)
				.Select(facing => CheckFacings.Mask(sequence.GetSprite(frame, new(1024 * facing / facings)), mirror))
				.ToArray();

			var masks = Masks(false);

			if (masks.Any(mask => mask.Count == 0))
				continue;

			var mirrored = Masks(true);
			var error = CheckFacings.Check(masks, mirrored);

			if (error == null)
				continue;

			emitError($"Sequence `{image}.{name}`: its {facings} facings {error}, check count and start.");

			if (!string.IsNullOrEmpty(dump))
				CheckFacings.Dump(Path.Combine(dump, $"{image}.{name}.png"), masks, mirrored);
		}
	}

	private static string? Check(HashSet<int2>[] masks, HashSet<int2>[] mirrored)
	{
		var facings = masks.Length;

		if (Enumerable.Range(0, facings).Any(k => masks[k].SetEquals(masks[(k + 1) % facings])))
			return null;

		float Pairing(int shift) => Enumerable.Range(0, facings)
			.Average(k => CheckFacings.Overlap(masks[k], mirrored[(2 * facings - k + shift) % facings]));

		var expected = Pairing(0);
		var shifted = Math.Max(Pairing(-1), Pairing(1));

		return shifted - expected > CheckFacings.Margin ? $"do not mirror each other ({expected:F2} vs {shifted:F2})" : null;
	}

	// For looking at a failed sequence: its facings as silhouettes, top row as they are, bottom row mirrored, both
	// in facing order. Set OPENKRUSH_FACINGS_DUMP to a directory to get these.
	private static void Dump(string path, HashSet<int2>[] masks, HashSet<int2>[] mirrored)
	{
		var all = masks.Concat(mirrored).SelectMany(mask => mask).ToArray();
		var min = new int2(all.Min(p => p.X), all.Min(p => p.Y));
		var size = new int2(all.Max(p => p.X) - min.X + 3, all.Max(p => p.Y) - min.Y + 3);
		var width = size.X * masks.Length;
		var data = new byte[width * size.Y * 2 * 4];

		for (var row = 0; row < 2; row++)
		for (var i = 0; i < masks.Length; i++)
		{
			foreach (var p in (row == 0 ? masks : mirrored)[i])
			{
				var offset = ((row * size.Y + p.Y - min.Y + 1) * width + i * size.X + p.X - min.X + 1) * 4;
				data[offset + 3] = 255;
			}

			// A grey line separates the facings.
			for (var y = 0; y < size.Y; y++)
			{
				var offset = ((row * size.Y + y) * width + i * size.X) * 4;
				data[offset] = data[offset + 1] = data[offset + 2] = 128;
				data[offset + 3] = 255;
			}
		}

		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		new Png(data, SpriteFrameType.Rgba32, width, size.Y * 2).Save(path);
	}

	// The opaque pixels, relative to the sprite's origin.
	private static HashSet<int2> Mask(Sprite sprite, bool mirror)
	{
		var mask = new HashSet<int2>();
		var data = sprite.Sheet.GetData();
		var stride = sprite.Sheet.Size.Width * 4;
		var channel = sprite.Channel == TextureChannel.RGBA ? 3 : new[] { 2, 1, 0, 3 }[(int)sprite.Channel];
		var left = (int)Math.Round(sprite.Offset.X - sprite.Bounds.Width / 2f);
		var top = (int)Math.Round(sprite.Offset.Y - sprite.Bounds.Height / 2f);

		for (var y = 0; y < sprite.Bounds.Height; y++)
		for (var x = 0; x < sprite.Bounds.Width; x++)
		{
			if (data[(sprite.Bounds.Y + y) * stride + (sprite.Bounds.X + x) * 4 + channel] == 0)
				continue;

			var px = left + x;
			mask.Add(new(mirror ? -px : px, top + y));
		}

		return mask;
	}

	private static float Overlap(HashSet<int2> a, HashSet<int2> b)
	{
		var best = 0f;

		for (var dy = -CheckFacings.ShiftY; dy <= CheckFacings.ShiftY; dy++)
		for (var dx = -CheckFacings.ShiftX; dx <= CheckFacings.ShiftX; dx++)
		{
			var shift = new int2(dx, dy);
			var common = b.Count(p => a.Contains(p + shift));
			best = Math.Max(best, common / (float)(a.Count + b.Count - common));
		}

		return best;
	}
}
