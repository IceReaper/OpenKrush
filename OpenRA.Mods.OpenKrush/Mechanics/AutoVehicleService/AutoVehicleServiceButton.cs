// SPDX-License-Identifier: GPL-3.0-or-later

using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.OpenKrush.Mechanics.AutoToolbar;
using OpenRA.Mods.OpenKrush.Widgets.Ingame;
using OpenRA.Mods.OpenKrush.Widgets.Ingame.Buttons;
using OpenRA.Primitives;

namespace OpenRA.Mods.OpenKrush.Mechanics.AutoVehicleService;

public sealed class AutoVehicleServiceButton : SidebarButtonWidget
{
	private VehicleServiceManager Manager => Sidebar.IngameUi.World.WorldActor.TraitOrDefault<VehicleServiceManager>();

	public AutoVehicleServiceButton(SidebarWidget sidebar)
		: base(sidebar, "button")
	{
		TooltipTitle = "Auto Vehicle Repair";
	}

	protected override bool HandleLeftClick(MouseInput input)
	{
		World world = Sidebar.IngameUi.World;
		if (world.LocalPlayer != null && !world.IsReplay)
		{
			world.IssueOrder(new Order("AutoVehicleServiceToggle", world.LocalPlayer.PlayerActor, queued: false));
		}
		return true;
	}

	protected override bool HandleRightClick(MouseInput input)
	{
		return HandleLeftClick(input);
	}

	protected override bool IsUsable()
	{
		return Sidebar.IngameUi.World.LocalPlayer != null;
	}

	public override void Tick()
	{
		Active = Manager != null && Manager.Enabled(Sidebar.IngameUi.World.LocalPlayer);
		TooltipText = "Automatic vehicle return to Repair Bay: " + (Active ? "ON" : "OFF") + ".\nRight-click to toggle.\nYour bays repair your vehicles first, then allies.\nLowest remaining health percentage goes first.\nDistance, repair speed and reserved work balance queues.\nFull repair: resume tasks or return to original position.\nNew manual orders take priority until healed or AUTO re-enabled.";
	}

	protected override void DrawContents()
	{
		Sidebar.Buttons.PlayFetchIndex("repair", Zero);
		WidgetUtils.DrawSpriteCentered(Sidebar.Buttons.Image, Sidebar.IngameUi.Palette, Center);
		Game.Renderer.Fonts["TinyBold"].DrawTextWithContrast("AUTO", new float2(RenderBounds.X + 6, RenderBounds.Bottom - 14), Active ? Sidebar.IngameUi.World.LocalPlayer.Color : Color.White, Color.Black, Color.Black, 1);
	}

	private static int Zero()
	{
		return 0;
	}

	public override void Draw()
	{
		AutoToolbarVisual.DrawVehicle(this, Sidebar);
	}
}
