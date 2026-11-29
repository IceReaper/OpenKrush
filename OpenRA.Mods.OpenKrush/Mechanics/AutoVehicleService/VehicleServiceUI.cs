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

	public static void Layout(SidebarWidget sidebar)
	{
		SidebarButtonWidget sidebarButtonWidget = (SidebarButtonWidget)ServiceReflection.Read(sidebar, "research");
		SidebarButtonWidget sidebarButtonWidget2 = (SidebarButtonWidget)ServiceReflection.Read(sidebar, "repair");
		SidebarButtonWidget sidebarButtonWidget3 = (SidebarButtonWidget)ServiceReflection.Read(sidebar, "radar");
		SidebarButtonWidget sidebarButtonWidget4 = (SidebarButtonWidget)ServiceReflection.Read(sidebar, "options");
		foreach (Widget child in sidebar.Children)
		{
			if (child is AutoVehicleServiceButton)
			{
				child.Bounds.Y = sidebarButtonWidget.Bounds.Y + 48;
				sidebarButtonWidget2.Bounds.Y = child.Bounds.Y + 48;
				sidebarButtonWidget3.Bounds.Y = Math.Max(sidebarButtonWidget3.Bounds.Y, sidebarButtonWidget2.Bounds.Y + 48);
				sidebarButtonWidget4.Bounds.Y = Math.Max(sidebarButtonWidget4.Bounds.Y, sidebarButtonWidget3.Bounds.Y + 48);
			}
		}
	}
}
