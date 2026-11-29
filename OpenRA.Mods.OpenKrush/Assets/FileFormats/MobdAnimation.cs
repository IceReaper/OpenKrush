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

namespace OpenRA.Mods.OpenKrush.Assets.FileFormats;

public class MobdAnimation
{
	public readonly MobdFrame[] Frames;

	public MobdAnimation(Stream stream)
	{
		int num = 0;
		int num2 = num + ((stream.Position == 206881) ? 2 : 0);
		long position = stream.Position;
		num = num2 + ((position == 2402253 || position == 2402293) ? 1 : 0) + ((stream.Position == 2514793) ? 1 : 0);
		stream.ReadUInt32();
		List<MobdFrame> list = new List<MobdFrame>();
		while (true)
		{
			int num3 = stream.ReadInt32();
			if (num3 == 0 || num3 == -1)
			{
				break;
			}

			long position2 = stream.Position;
			stream.Position = num3;
			MobdFrame item = new MobdFrame(stream);
			list.Add(item);
			if (num-- > 0)
			{
				list.Add(item);
			}

			stream.Position = position2;
		}

		Frames = list.ToArray();
	}
}
