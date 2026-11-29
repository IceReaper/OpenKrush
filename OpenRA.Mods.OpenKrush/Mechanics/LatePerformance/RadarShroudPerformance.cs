// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.CompilerServices;
using OpenRA.Graphics;
using OpenRA.Mods.OpenKrush.Widgets.Ingame;

namespace OpenRA.Mods.OpenKrush.Mechanics.LatePerformance;

public static class RadarShroudPerformance
{
	private static readonly ConditionalWeakTable<RadarWidget, RadarShroudState> states = new ConditionalWeakTable<RadarWidget, RadarShroudState>();

	private static readonly ConditionalWeakTable<RadarWidget, RadarShroudState>.CreateValueCallback create = Create;

	private static RadarShroudState Create(RadarWidget widget)
	{
		return new RadarShroudState();
	}

	public static void Update(RadarWidget widget, IngameUiWidget ui, Sheet sheet, byte[] data)
	{
		Player renderPlayer = ui.World.RenderPlayer;
		states.GetValue(widget, create).Update(ui.World.Map, renderPlayer?.Shroud, sheet, data);
	}

	public static void Commit(RadarWidget widget, Sheet sheet)
	{
		RadarShroudState value = states.GetValue(widget, create);
		if (!value.Initialized || value.Changed)
		{
			sheet.CommitBufferedData();
			value.Changed = false;
		}
	}

	public static void Removed(RadarWidget widget)
	{
		if (states.TryGetValue(widget, out var value))
		{
			value.Detach();
		}
		states.Remove(widget);
	}
}
