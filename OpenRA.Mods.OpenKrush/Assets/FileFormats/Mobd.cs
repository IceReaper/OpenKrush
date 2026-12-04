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

namespace OpenRA.Mods.OpenKrush.Assets.FileFormats;

public class Mobd
{
	public readonly MobdAnimation[] RotationalAnimations;
	public readonly MobdAnimation[] SimpleAnimations;

	// Without pixels, only the frame layout, points and palettes are read: decoding the images is most of the cost.
	public Mobd(Stream stream, bool readPixels = true)
	{
		var fileStart = (uint)stream.Position;
		var firstFrameStart = stream.Length;

		var animationOffsets = new List<uint>();
		var rotationalAnimations = new List<MobdAnimation>();
		var simpleAnimations = new List<MobdAnimation>();

		while (stream.Position < firstFrameStart)
		{
			var value = stream.ReadInt32();

			if (value == 0 || (value < stream.Position && value >= fileStart))
			{
				stream.Position -= 4;

				break;
			}

			animationOffsets.Add((uint)(stream.Position - 4));

			while (true)
			{
				value = stream.ReadInt32();

				if (value is -1 or 0)
					break;

				firstFrameStart = Math.Min(firstFrameStart, value);
			}
		}

		while (stream.Position < firstFrameStart)
		{
			var value = stream.ReadUInt32();

			if (value == 0)
				continue;

			animationOffsets.Remove(value);
			var returnPosition = stream.Position;
			stream.Position = value;
			rotationalAnimations.Add(new(stream, readPixels));
			stream.Position = returnPosition;
		}

		foreach (var animationOffset in animationOffsets)
		{
			stream.Position = animationOffset;
			simpleAnimations.Add(new(stream, readPixels));
		}

		this.RotationalAnimations = rotationalAnimations.ToArray();
		this.SimpleAnimations = simpleAnimations.ToArray();
	}
}
