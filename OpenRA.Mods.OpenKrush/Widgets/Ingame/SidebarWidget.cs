#region Copyright & License Information

/*
 * Copyright 2007-2022 The OpenKrush Developers (see AUTHORS)
 * This file is part of OpenKrush, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */

#endregion

namespace OpenRA.Mods.OpenKrush.Widgets.Ingame;

using Buttons;
using Common.Widgets;
using Graphics;
using OpenRA.Widgets;
using Primitives;

public sealed class SidebarWidget : Widget
{
	public const string Identifier = "OPENKRUSH_SIDEBAR";

	[FluentReference]
	private const string InfantryTooltip = "button-sidebar-infantry-tooltip";

	[FluentReference]
	private const string VehiclesTooltip = "button-sidebar-vehicles-tooltip";

	[FluentReference]
	private const string ConstructiblesTooltip = "button-sidebar-constructibles-tooltip";

	[FluentReference]
	private const string AircraftsTooltip = "button-sidebar-aircrafts-tooltip";

	[FluentReference]
	private const string BuildingsTooltip = "button-sidebar-buildings-tooltip";

	[FluentReference]
	private const string TowersTooltip = "button-sidebar-towers-tooltip";

	[FluentReference]
	private const string WallsTooltip = "button-sidebar-walls-tooltip";
	public readonly IngameUiWidget IngameUi;

	public readonly Animation Buttons;
	public readonly Animation Font;
	public readonly Rectangle ButtonArea;

	// The production categories a mod can list in its SidebarCategories metric: the queue types each one shows, whether
	// it shows the constructible slots of those queues instead of their other items, its hotkey and tooltip. KKnD and
	// KKnD2 show different categories, each in the order of the original game.
	private static readonly Dictionary<string, (string[] Queues, bool Constructibles, string Hotkey, string Tooltip)> Categories = new()
	{
		{ "infantry", (new[] { "infantry" }, false, "Infantry", SidebarWidget.InfantryTooltip) },
		{ "vehicle", (new[] { "vehicle", "beast" }, false, "Vehicles", SidebarWidget.VehiclesTooltip) },
		{ "constructible", (new[] { "vehicle" }, true, "Constructibles", SidebarWidget.ConstructiblesTooltip) },
		{ "aircraft", (new[] { "aircraft" }, false, "Aircrafts", SidebarWidget.AircraftsTooltip) },
		{ "building", (new[] { "building" }, false, "Buildings", SidebarWidget.BuildingsTooltip) },
		{ "tower", (new[] { "tower" }, false, "Towers", SidebarWidget.TowersTooltip) },
		{ "wall", (new[] { "wall" }, false, "Walls", SidebarWidget.WallsTooltip) }
	};

	private readonly int categories;
	private readonly BomberButtonWidget bomber;
	private readonly SellButtonWidget sell;
	private readonly ResearchButtonWidget research;
	private readonly RepairButtonWidget repair;
	private readonly RadarButtonWidget radar;
	private readonly OptionsButtonWidget options;

	public SidebarWidget(IngameUiWidget ingameUi)
	{
		this.IngameUi = ingameUi;
		this.Id = SidebarWidget.Identifier;

		this.Buttons = new(this.IngameUi.World, $"sidebar-{this.IngameUi.World.LocalPlayer.Faction.InternalName}");
		this.Font = new(this.IngameUi.World, "font");

		ChromeMetrics.TryGet($"ButtonArea-{this.IngameUi.World.LocalPlayer.Faction.InternalName}", out this.ButtonArea);

		var categories = ChromeMetrics.Get<string[]>("SidebarCategories");
		this.categories = categories.Length;

		for (var i = 0; i < categories.Length; i++)
		{
			var (queues, constructibles, hotkey, tooltip) = SidebarWidget.Categories[categories[i]];
			this.AddChild(new ProductionCategoryButtonWidget(this, i, categories[i], queues, constructibles, hotkey, tooltip));
		}

		this.AddChild(this.bomber = new(this));

		this.AddChild(this.sell = new(this));
		this.AddChild(this.research = new(this));
		this.AddChild(this.repair = new(this));

		this.AddChild(this.radar = new(this));
		this.AddChild(this.options = new(this));

		this.Resize();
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
		// Below the categories, the other buttons come in groups, separated by a gap when there is room for it.
		var n = this.categories;

		if (this.Bounds.Height < (n + 9) * SidebarButtonWidget.Size)
		{
			this.bomber.Bounds.Y = n * SidebarButtonWidget.Size;
			this.sell.Bounds.Y = (n + 1) * SidebarButtonWidget.Size;
			this.research.Bounds.Y = (n + 2) * SidebarButtonWidget.Size;
			this.repair.Bounds.Y = (n + 3) * SidebarButtonWidget.Size;
			this.radar.Bounds.Y = (n + 4) * SidebarButtonWidget.Size;
			this.options.Bounds.Y = (n + 5) * SidebarButtonWidget.Size;
		}
		else
		{
			this.bomber.Bounds.Y = (n + 1) * SidebarButtonWidget.Size;
			this.sell.Bounds.Y = (n + 3) * SidebarButtonWidget.Size;
			this.research.Bounds.Y = (n + 4) * SidebarButtonWidget.Size;
			this.repair.Bounds.Y = (n + 5) * SidebarButtonWidget.Size;
			this.radar.Bounds.Y = (n + 7) * SidebarButtonWidget.Size;
			this.options.Bounds.Y = (n + 8) * SidebarButtonWidget.Size;
		}
	}

	public override void Draw()
	{
		for (var y = 0; y < this.Bounds.Height; y += SidebarButtonWidget.Size)
		{
			this.Buttons.PlayFetchIndex("button", () => 0);

			WidgetUtils.DrawSpriteCentered(
				this.Buttons.Image,
				this.IngameUi.Palette,
				new(this.RenderBounds.X + SidebarButtonWidget.Size / 2, y + SidebarButtonWidget.Size / 2)
			);
		}
	}

	public void CloseAllBut(SidebarButtonWidget keepOpen)
	{
		foreach (var widget in this.Children.Where(w => w != keepOpen && w is ProductionCategoryButtonWidget or BomberButtonWidget))
			((SidebarButtonWidget)widget).Active = false;
	}

	public void SelectFactory(Actor factory, string category)
	{
		if (this.Children.FirstOrDefault(
				child => child is ProductionCategoryButtonWidget { Constructibles: false } button && button.Categories.Contains(category)
			) is not
			ProductionCategoryButtonWidget categoryButton)
			return;

		this.CloseAllBut(categoryButton);
		categoryButton.Active = true;

		categoryButton.SelectFactory(factory);
	}
}
