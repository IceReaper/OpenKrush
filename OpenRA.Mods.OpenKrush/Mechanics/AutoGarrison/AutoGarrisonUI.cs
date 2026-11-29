// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using OpenRA.Mods.OpenKrush.Widgets.Ingame;
using OpenRA.Mods.OpenKrush.Widgets.Ingame.Buttons;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.AutoGarrison;

public static class AutoGarrisonUI
{
	public static bool RightClick(ProductionItemButtonWidget widget, MouseInput input)
	{
		if (!AutoGarrisonManager.IsUnit(widget.Item))
		{
			return false;
		}
		if (!input.Modifiers.HasModifier(Modifiers.Shift))
		{
			return false;
		}
		if (!(widget.Parent is ProductionPaletteColumnWidget productionPaletteColumnWidget))
		{
			return false;
		}
		World world = productionPaletteColumnWidget.Queue.Actor.World;
		if (world.LocalPlayer == null || world.LocalPlayer != productionPaletteColumnWidget.Queue.Actor.Owner || world.IsReplay)
		{
			return true;
		}
		if (world.WorldActor.TraitOrDefault<AutoGarrisonManager>() != null)
		{
			world.IssueOrder(new Order(AutoGarrisonManager.IsRepairUnit(widget.Item) ? "AutoRepairToggle" : "AutoGarrisonToggle", world.LocalPlayer.PlayerActor, Target.FromActor(productionPaletteColumnWidget.Queue.Actor), queued: false));
		}
		return true;
	}

	public static void Update(ProductionItemButtonWidget widget)
	{
		if (AutoGarrisonManager.IsUnit(widget.Item) && widget.Parent is ProductionPaletteColumnWidget productionPaletteColumnWidget)
		{
			AutoGarrisonManager autoGarrisonManager = productionPaletteColumnWidget.Queue.Actor.World.WorldActor.TraitOrDefault<AutoGarrisonManager>();
			bool flag = AutoGarrisonManager.IsRepairUnit(widget.Item);
			bool flag2 = autoGarrisonManager != null && (flag ? autoGarrisonManager.RepairEnabled(productionPaletteColumnWidget.Queue.Actor) : autoGarrisonManager.Enabled(productionPaletteColumnWidget.Queue.Actor));
			string text = widget.TooltipText ?? "";
			int num = text.IndexOf("\nShift+right-click: toggle automatic", StringComparison.Ordinal);
			if (num >= 0)
			{
				text = text.Substring(0, num);
			}
			widget.TooltipText = text + "\nShift+right-click: toggle automatic " + (flag ? "repair" : "garrison") + " (" + (flag2 ? "ON" : "OFF") + ") in this barracks only.\nOwn buildings first, then random ally buildings.\n" + (flag ? "One technician per building; wait until repair finishes.\nNo damaged targets: pause training." : "No free slots: pause training; resumes when needed.") + "\nRight-click: cancel training. Left-click: manual training.";
		}
	}

	public static void Draw(ProductionItemButtonWidget widget)
	{
		if (AutoGarrisonManager.IsUnit(widget.Item) && widget.Parent is ProductionPaletteColumnWidget productionPaletteColumnWidget)
		{
			AutoGarrisonManager autoGarrisonManager = productionPaletteColumnWidget.Queue.Actor.World.WorldActor.TraitOrDefault<AutoGarrisonManager>();
			if (autoGarrisonManager != null && (AutoGarrisonManager.IsRepairUnit(widget.Item) ? autoGarrisonManager.RepairEnabled(productionPaletteColumnWidget.Queue.Actor) : autoGarrisonManager.Enabled(productionPaletteColumnWidget.Queue.Actor)))
			{
				Rectangle renderBounds = widget.RenderBounds;
				Color color = productionPaletteColumnWidget.Queue.Actor.Owner.Color;
				Game.Renderer.RgbaColorRenderer.FillRect(new float3(renderBounds.X + 11, renderBounds.Y + 2, 0f), new float3(renderBounds.Right - 2, renderBounds.Y + 16, 0f), Color.FromArgb(230, 8, 14, 20));
				Game.Renderer.Fonts["TinyBold"].DrawTextWithContrast("AUTO", new float2(renderBounds.X + 13, renderBounds.Y + 2), color, Color.Black, Color.Black, 1);
			}
		}
	}
}
