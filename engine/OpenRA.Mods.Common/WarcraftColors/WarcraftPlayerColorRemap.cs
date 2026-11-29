// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using OpenRA.Graphics;
using OpenRA.Primitives;

namespace OpenRA.Mods.Common.WarcraftColors;

public sealed class WarcraftPlayerColorRemap : PlayerColorRemap, IPaletteRemap
{
	private readonly int[] indices;

	private readonly float brightness;

	public WarcraftPlayerColorRemap(int[] indices, float hue, float saturation, Color color)
		: base(indices, hue, saturation)
	{
		this.indices = indices;
		(float, float, float) tuple = color.ToLinear();
		brightness = Math.Max(tuple.Item1, Math.Max(tuple.Item2, tuple.Item3));
	}

	public new Color GetRemappedColor(Color original, int index)
	{
		if (Array.IndexOf(indices, index) < 0)
		{
			return original;
		}
		(float, float, float) tuple = base.GetRemappedColor(original, index).ToLinear();
		return Color.FromLinear(original.A, tuple.Item1 * brightness, tuple.Item2 * brightness, tuple.Item3 * brightness);
	}
}
