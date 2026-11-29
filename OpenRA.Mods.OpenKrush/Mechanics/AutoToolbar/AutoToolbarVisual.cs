// SPDX-License-Identifier: GPL-3.0-or-later

using OpenRA.Graphics;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.OpenKrush.Mechanics.AutoVehicleService;
using OpenRA.Mods.OpenKrush.Widgets.Ingame;
using OpenRA.Mods.OpenKrush.Widgets.Ingame.Buttons;
using OpenRA.Primitives;

namespace OpenRA.Mods.OpenKrush.Mechanics.AutoToolbar;

public static class AutoToolbarVisual
{
	public static void DrawResearch(ResearchButtonWidget widget, SidebarWidget sidebar, bool available, bool automatic)
	{
		Draw(widget, sidebar, "research", available, available && automatic, widget.Active);
	}

	public static void DrawVehicle(AutoVehicleServiceButton widget, SidebarWidget sidebar)
	{
		World world = sidebar.IngameUi.World;
		VehicleServiceManager vehicleServiceManager = world.WorldActor.TraitOrDefault<VehicleServiceManager>();
		var player = world.LocalPlayer;
		Draw(widget, sidebar, "repair", player != null, player != null && vehicleServiceManager?.Enabled(player) == true, manual: false);
	}

	public static void Draw(SidebarButtonWidget widget, SidebarWidget sidebar, string sequence, bool usable, bool automatic, bool manual)
	{
		Rectangle renderBounds = widget.RenderBounds;
		int2 int3 = new int2(renderBounds.X + 24, renderBounds.Y + 24);
		WidgetUtils.FillRectWithColor(renderBounds, Color.Black);
		sidebar.Buttons.PlayFetchIndex((!automatic & manual & usable) ? "button-down" : "button", Zero);
		WidgetUtils.DrawSpriteCentered(sidebar.Buttons.Image, sidebar.IngameUi.Palette, int3);
		if (usable)
		{
			if (automatic)
			{
				WidgetUtils.FillRectWithColor(renderBounds, Color.FromArgb(32, 255, 255, 255));
			}
			sidebar.Buttons.PlayFetchIndex(sequence, Zero);
			WidgetUtils.DrawSpriteCentered(sidebar.Buttons.Image, sidebar.IngameUi.Palette, int3);
			if (automatic)
			{
				Color color = ((sidebar.IngameUi.World.LocalPlayer == null) ? Color.White : sidebar.IngameUi.World.LocalPlayer.Color);
				RgbaColorRenderer rgbaColorRenderer = Game.Renderer.RgbaColorRenderer;
				rgbaColorRenderer.DrawRect(new float3(renderBounds.X + 2, renderBounds.Y + 2, 0f), new float3(renderBounds.Right - 2, renderBounds.Bottom - 2, 0f), 1f, color);
				rgbaColorRenderer.FillRect(new float3(renderBounds.X + 4, renderBounds.Bottom - 15, 0f), new float3(renderBounds.Right - 4, renderBounds.Bottom - 3, 0f), Color.FromArgb(220, 4, 7, 10));
				SpriteFont spriteFont = Game.Renderer.Fonts["TinyBold"];
				int2 int4 = spriteFont.Measure("AUTO");
				spriteFont.DrawTextWithContrast("AUTO", new float2((float)renderBounds.X + (float)(renderBounds.Width - int4.X) / 2f, renderBounds.Bottom - 14), color, Color.Black, Color.Black, 1);
			}
		}
	}

	private static int Zero()
	{
		return 0;
	}
}
