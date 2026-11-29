// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using OpenRA.Graphics;
using OpenRA.Primitives;

namespace OpenRA.Mods.Common.WarcraftColors;

public static class WarcraftPalette
{
	public static readonly string[] Entries = new string[24]
	{
		"FF0303|Red", "0042FF|Blue", "1CE6B9|Teal", "540081|Purple", "FFFC00|Yellow", "FE8A0E|Orange", "20C000|Green", "E55BB0|Pink", "959697|Gray", "7EBFF1|Light Blue",
		"106246|Dark Green", "4E2A04|Brown", "9B0000|Maroon", "0000C3|Navy", "00EAFF|Turquoise", "BE00FE|Violet", "EBCD87|Wheat", "F8A48B|Peach", "BFFF80|Mint", "DCB9EB|Lavender",
		"282828|Coal", "EBF0FF|Snow", "00781E|Emerald", "A46F33|Peanut"
	};

	public static Color Get(int index)
	{
		string text = Entries[index];
		return Color.FromArgb(255, Convert.ToInt32(text.Substring(0, 2), 16), Convert.ToInt32(text.Substring(2, 2), 16), Convert.ToInt32(text.Substring(4, 2), 16));
	}

	public static string Name(int index)
	{
		return Entries[index].Substring(7);
	}

	public static int Index(Color color)
	{
		for (int i = 0; i < Entries.Length; i++)
		{
			if (Get(i) == color)
			{
				return i;
			}
		}
		return -1;
	}

	public static bool TryPreserve(Color asked, IEnumerable<Color> playerColors, Action<string> onError, out Color result)
	{
		result = asked;
		int num = Index(asked);
		if (num < 0)
		{
			return false;
		}
		HashSet<Color> hashSet = new HashSet<Color>(playerColors);
		for (int i = 0; i < Entries.Length; i++)
		{
			Color color = Get((num + i) % Entries.Length);
			if (!hashSet.Contains(color))
			{
				result = color;
				if (i != 0)
				{
					onError?.Invoke("That WC3 color is already in use. The next available color was selected.");
				}
				return true;
			}
		}
		return false;
	}

	public static PlayerColorRemap CreateRemap(int[] indices, float hue, float saturation, Color color)
	{
		if (Index(color) < 0)
		{
			return new PlayerColorRemap(indices, hue, saturation);
		}
		return new WarcraftPlayerColorRemap(indices, hue, saturation, color);
	}
}
