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

public class MobdAnimation
{
	public readonly MobdFrame[] Frames;

	public MobdAnimation(Stream stream, bool readPixels)
	{
		// TODO this is likely the animation speed.
		//      Pattern is 0x00aabbcc
		//      0x00000010
		//      0x00aaaa2a
		//      flipping the bytes to 0xccbbaa00 makes more sence:
		//      0x10000000
		//      0x2aaaaa00
		//      Notes:
		//      0x10000000 is the most common value
		//      cc is never 00
		//      aa and bb often consist of the same value: 0000 1111 8888 aaaa ...
		stream.ReadUInt32(); // TODO Unk

		var frames = new List<MobdFrame>();

		while (true)
		{
			var value = stream.ReadInt32();

			if (value is 0 or -1)
				break; // TODO 0 might mean "repeat", -1 might mean "do not repeat"

			var returnPosition = stream.Position;
			stream.Position = value;
			var frame = new MobdFrame(stream, readPixels);
			frames.Add(frame);

			stream.Position = returnPosition;
		}

		this.Frames = frames.ToArray();
	}
}
