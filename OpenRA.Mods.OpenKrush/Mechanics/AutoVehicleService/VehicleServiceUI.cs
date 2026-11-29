// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using OpenRA.Mods.OpenKrush.Widgets.Ingame;
using OpenRA.Mods.OpenKrush.Widgets.Ingame.Buttons;
using OpenRA.Widgets;

namespace OpenRA.Mods.OpenKrush.Mechanics.AutoVehicleService;

public static class VehicleServiceUI
{
	public static void Attach(SidebarWidget sidebar)
	{
		foreach (Widget child in sidebar.Children)
		{
			if (child is AutoVehicleServiceButton)
			{
				return;
			}
		}
		sidebar.AddChild(new AutoVehicleServiceButton(sidebar));
	}

	public static void Layout(SidebarWidget sidebar, ResearchButtonWidget research, RepairButtonWidget repair, RadarButtonWidget radar, OptionsButtonWidget options)
	{
		foreach (Widget child in sidebar.Children)
		{
			if (child is AutoVehicleServiceButton)
			{
				child.Bounds.Y = research.Bounds.Y + 48;
				repair.Bounds.Y = child.Bounds.Y + 48;
				radar.Bounds.Y = Math.Max(radar.Bounds.Y, repair.Bounds.Y + 48);
				options.Bounds.Y = Math.Max(options.Bounds.Y, radar.Bounds.Y + 48);
			}
		}
	}
}
