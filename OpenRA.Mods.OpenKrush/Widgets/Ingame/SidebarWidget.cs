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

using OpenRA.Mods.OpenKrush.Mechanics.AutoVehicleService;
namespace OpenRA.Mods.OpenKrush.Widgets.Ingame;

using Buttons;
using Common.Widgets;
using Graphics;
using OpenRA.Widgets;
using Primitives;

public sealed class SidebarWidget : Widget
{
	public const string Identifier = "OPENKRUSH_SIDEBAR";
	public readonly IngameUiWidget IngameUi;

	public readonly Animation Buttons;
	public readonly Animation Font;
	public readonly Rectangle ButtonArea;

	private readonly BomberButtonWidget bomber;
	private readonly SellButtonWidget sell;
	private readonly ResearchButtonWidget research;
	private readonly RepairButtonWidget repair;
	private readonly RadarButtonWidget radar;
	private readonly OptionsButtonWidget options;

	public SidebarWidget(IngameUiWidget ingameUi)
	{
		IngameUi = ingameUi;
		Id = "OPENKRUSH_SIDEBAR";
		Buttons = new Animation(IngameUi.World, "sidebar-" + IngameUi.World.LocalPlayer.Faction.InternalName);
		Font = new Animation(IngameUi.World, "font");
		ChromeMetrics.TryGet<Rectangle>("ButtonArea-" + IngameUi.World.LocalPlayer.Faction.InternalName, out ButtonArea);
		AddChild(new ProductionCategoryButtonWidget(this, 0, new string[1] { "infantry" }, "Infantry"));
		AddChild(new ProductionCategoryButtonWidget(this, 1, new string[2] { "vehicle", "beast" }, "Vehicles"));
		AddChild(new ProductionCategoryButtonWidget(this, 2, new string[1] { "building" }, "Buildings"));
		AddChild(new ProductionCategoryButtonWidget(this, 3, new string[1] { "tower" }, "Towers"));
		AddChild(new ProductionCategoryButtonWidget(this, 4, new string[1] { "wall" }, "Walls"));
		AddChild(bomber = new BomberButtonWidget(this));
		AddChild(sell = new SellButtonWidget(this));
		AddChild(research = new ResearchButtonWidget(this));
		AddChild(repair = new RepairButtonWidget(this));
		AddChild(radar = new RadarButtonWidget(this));
		AddChild(options = new OptionsButtonWidget(this));
		Resize();
		VehicleServiceUI.Attach(this);
	}

	private void Resize()
	{
		this.Bounds = new(Game.Renderer.Resolution.Width - SidebarButtonWidget.Size, 0, SidebarButtonWidget.Size, Game.Renderer.Resolution.Height);
	}

	public override bool HandleMouseInput(MouseInput mi)
	{
		return this.EventBounds.Contains(mi.Location);
	}

	public override void Tick()
	{
		if (Bounds.Height < 672)
		{
			bomber.Bounds.Y = 240;
			sell.Bounds.Y = 288;
			research.Bounds.Y = 336;
			repair.Bounds.Y = 384;
			radar.Bounds.Y = 432;
			options.Bounds.Y = 480;
			VehicleServiceUI.Layout(this, this.research, this.repair, this.radar, this.options);
		}
		else
		{
			bomber.Bounds.Y = 288;
			sell.Bounds.Y = 384;
			research.Bounds.Y = 432;
			repair.Bounds.Y = 480;
			radar.Bounds.Y = 576;
			options.Bounds.Y = 624;
			VehicleServiceUI.Layout(this, this.research, this.repair, this.radar, this.options);
		}
	}

	public override void Draw()
	{
		if (Bounds.Height <= 0)
			return;
		Buttons.Round19PlayFrame("button", 0);
		var image = Buttons.Image;
		for (var y = 0; y < Bounds.Height; y += 48)
			WidgetUtils.DrawSpriteCentered(image, IngameUi.Palette, new float2(RenderBounds.X + 24, y + 24));
	}

	public void CloseAllBut(SidebarButtonWidget keepOpen)
	{
		foreach (var widget in this.Children.Where(w => w != keepOpen && w is ProductionCategoryButtonWidget or BomberButtonWidget))
			((SidebarButtonWidget)widget).Active = false;
	}

	public void SelectFactory(Actor factory, string category)
	{
		if (this.Children.FirstOrDefault(child => child is ProductionCategoryButtonWidget button && button.Categories.Contains(category)) is not
			ProductionCategoryButtonWidget categoryButton)
			return;

		this.CloseAllBut(categoryButton);
		categoryButton.Active = true;

		categoryButton.SelectFactory(factory);
	}
}
