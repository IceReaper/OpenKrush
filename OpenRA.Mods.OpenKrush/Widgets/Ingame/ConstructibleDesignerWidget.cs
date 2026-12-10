#region Copyright & License Information

/*
 * Copyright 2007-2026 The OpenKrush Developers (see AUTHORS)
 * This file is part of OpenKrush, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */

#endregion

namespace OpenRA.Mods.OpenKrush.Widgets.Ingame;

using Buttons;
using Common.Traits;
using Common.Traits.Render;
using Common.Widgets;
using Graphics;
using Mechanics.Constructibles;
using Mechanics.Constructibles.Traits;
using OpenRA.Widgets;
using Primitives;

// The KKnD2 designer, opened by the top button of a factory's constructible column and docked to its left: pick a
// chassis, one turret and any modifiers within the chassis points, then store the design with the arrow next to a slot.
// The slots belong to that factory only. Like the sidebar, it uses the original symbols on the 48x48 button backgrounds.
public sealed class ConstructibleDesignerWidget : Widget
{
	[FluentReference("used", "available", "cost")]
	private const string SummaryLabel = "label-constructible-designer-summary";

	[FluentReference("cost")]
	private const string TooltipCost = "label-production-tooltip-cost";

	[FluentReference("time")]
	private const string TooltipTime = "label-production-tooltip-time";

	[FluentReference("points")]
	private const string TooltipPoints = "label-constructible-designer-points";

	private const int Size = SidebarButtonWidget.Size;
	private const int ArrowWidth = ConstructibleDesignerWidget.Size;
	private const int Margin = 6;

	// The cost and points fill the top row left of the columns: the arrows, chassis and turret columns below.
	private const int SummaryColumns = 3;

	private sealed record Entry(int Group, Sprite? Symbol, string Title, string Text, Func<bool> IsEnabled, Func<bool> IsSelected, Action OnClick)
	{
		public Rectangle Bounds;
	}

	private readonly ProductionPaletteColumnWidget column;
	private readonly ConstructibleProductionQueue queue;
	private readonly IngameUiWidget ingameUi;
	private readonly World world;
	private readonly Animation buttons;
	private readonly ConstructiblePartInfo[] parts;
	private readonly List<Entry> entries = new();
	private readonly HashSet<string> options = new();
	private readonly Sprite arrow;
	private readonly ActorInfo[] allChassis;
	private ActorInfo? chassis;
	private string? turret;
	private int2 mouse;
	private Entry? hovered;

	private ConstructibleDesignerWidget(ProductionPaletteColumnWidget column, ConstructibleProductionQueue queue, IngameUiWidget ingameUi, SidebarWidget sidebar)
	{
		this.column = column;
		this.queue = queue;
		this.ingameUi = ingameUi;
		this.world = ingameUi.World;
		this.buttons = sidebar.Buttons;

		this.buttons.PlayFetchIndex("constructible-arrow", () => 0);
		this.arrow = this.buttons.Image;

		var rules = this.world.Map.Rules;

		var allChassis = this.allChassis = queue.Slots()
			.SelectMany(slot => slot.TraitInfo<ConstructibleSlotInfo>().Chassis)
			.Distinct()
			.Select(name => rules.Actors[name])
			.ToArray();

		// Every chassis inherits the same parts and their symbols from the faction's constructible base actor.
		this.parts = allChassis.First().TraitInfos<ConstructiblePartInfo>().ToArray();
		var symbols = new Animation(this.world, allChassis.First().TraitInfo<RenderSpritesInfo>().Image ?? allChassis.First().Name);

		Sprite? Symbol(Animation animation, string? sequence)
		{
			if (sequence == null || !animation.HasSequence(sequence))
				return null;

			animation.PlayFetchIndex(sequence, () => 0);

			return animation.Image;
		}

		var player = this.world.LocalPlayer;

		// As in KKnD2, chassis and modifiers fill the column next to the arrows, the turrets the ones further left, each
		// in the order research unlocks them. Locked ones are left out.
		foreach (var chassis in allChassis.OrderBy(chassis => chassis.TraitInfo<ConstructibleChassisInfo>().Level))
		{
			var info = chassis.TraitInfo<ConstructibleChassisInfo>();
			var image = new Animation(this.world, chassis.TraitInfo<RenderSpritesInfo>().Image ?? chassis.Name);

			this.entries.Add(
				new(
					0,
					Symbol(image, info.DesignerIcon),
					FluentProvider.GetMessage(info.Name),
					this.Describe(chassis.TraitInfoOrDefault<ValuedInfo>()?.Cost ?? 0, info.BuildDuration, info.Points),
					() => ResearchesConstructiblesInfo.IsUnlocked(player, ResearchesConstructiblesInfo.ChassisId(chassis)),
					() => this.chassis == chassis,
					() => this.SelectChassis(chassis)
				)
			);
		}

		foreach (var part in this.parts.Where(part => part.Kind == ConstructiblePartKind.Option).OrderBy(part => part.Level))
		{
			this.entries.Add(
				this.PartEntry(
					0,
					Symbol(symbols, part.DesignerIcon),
					part,
					() => this.options.Contains(part.Id),
					() =>
					{
						if (!this.options.Remove(part.Id) && this.Fits(this.chassis, this.turret, this.options.Append(part.Id)))
							this.options.Add(part.Id);
					}
				)
			);
		}

		foreach (var part in this.parts.Where(part => part.Kind == ConstructiblePartKind.Turret).OrderBy(part => part.Level))
			this.entries.Add(this.PartEntry(1, Symbol(symbols, part.DesignerIcon), part, () => this.turret == part.Id, () => this.SelectTurret(part.Id)));

		// The designer always shows a valid design, starting with the cheapest one.
		this.chassis = allChassis.Where(chassis => ResearchesConstructiblesInfo.IsUnlocked(player, ResearchesConstructiblesInfo.ChassisId(chassis)))
			.MinBy(chassis => chassis.TraitInfoOrDefault<ValuedInfo>()?.Cost ?? 0);

		this.turret = this.CheapestTurret();
	}

	public static ConstructibleDesignerWidget Open(
		ProductionPaletteColumnWidget column,
		ConstructibleProductionQueue queue,
		IngameUiWidget ingameUi,
		SidebarWidget sidebar
	)
	{
		// One designer at a time: all of them dock at the same place.
		foreach (var open in ingameUi.Children.OfType<ConstructibleDesignerWidget>().ToArray())
			open.Close();

		var designer = new ConstructibleDesignerWidget(column, queue, ingameUi, sidebar);

		// Below the tooltip, which the designer uses too.
		ingameUi.AddChild(designer);
		ingameUi.Children.Remove(designer);
		ingameUi.Children.Insert(ingameUi.Children.IndexOf(ingameUi.Tooltip), designer);

		designer.Tick();

		return designer;
	}

	// Closing happens while the UI ticks its widgets, so the designer leaves the widget tree only afterwards.
	public void Close()
	{
		this.ShowTooltip(null);
		this.Visible = false;
		this.column.Designer = null;
		Game.RunAfterTick(() => this.Parent?.RemoveChild(this));
	}

	private string Describe(int cost, int buildDuration, int points)
	{
		return string.Join(
			"\n",
			FluentProvider.GetMessage(ConstructibleDesignerWidget.TooltipCost, "cost", cost),
			FluentProvider.GetMessage(ConstructibleDesignerWidget.TooltipTime, "time", WidgetUtils.FormatTime(buildDuration, false, this.world.Timestep)),
			FluentProvider.GetMessage(ConstructibleDesignerWidget.TooltipPoints, "points", points)
		);
	}

	private Entry PartEntry(int group, Sprite? symbol, ConstructiblePartInfo part, Func<bool> isSelected, Action onClick)
	{
		return new(
			group,
			symbol,
			FluentProvider.GetMessage(part.Name),
			this.Describe(part.Cost, part.BuildDuration, part.Points),
			() => ResearchesConstructiblesInfo.IsUnlocked(this.world.LocalPlayer, ResearchesConstructiblesInfo.PartId(part)),
			isSelected,
			onClick
		);
	}

	private bool Fits(ActorInfo? chassis, string? turret, IEnumerable<string> options)
	{
		return chassis != null && turret != null && ConstructibleDesign.Create(chassis, turret, options) != null;
	}

	private string? CheapestTurret()
	{
		return this.parts.Where(
				part => part.Kind == ConstructiblePartKind.Turret
					&& ResearchesConstructiblesInfo.IsUnlocked(this.world.LocalPlayer, ResearchesConstructiblesInfo.PartId(part))
					&& this.Fits(this.chassis, part.Id, [])
			)
			.MinBy(part => part.Cost)
			?.Id;
	}

	// Losing a research building locks its parts at once: they leave the design, which falls back to the cheapest one.
	private void DropLockedParts()
	{
		var player = this.world.LocalPlayer;

		bool Unlocked(string id)
		{
			return ResearchesConstructiblesInfo.IsUnlocked(player, ResearchesConstructiblesInfo.PartId(this.parts.First(part => part.Id == id)));
		}

		this.options.RemoveWhere(option => !Unlocked(option));

		if (this.chassis != null && !ResearchesConstructiblesInfo.IsUnlocked(player, ResearchesConstructiblesInfo.ChassisId(this.chassis)))
		{
			this.chassis = this.allChassis.Where(chassis => ResearchesConstructiblesInfo.IsUnlocked(player, ResearchesConstructiblesInfo.ChassisId(chassis)))
				.MinBy(chassis => chassis.TraitInfoOrDefault<ValuedInfo>()?.Cost ?? 0);

			this.options.Clear();
			this.turret = null;
		}

		if (this.turret == null || !Unlocked(this.turret))
			this.turret = this.CheapestTurret();
	}

	// Parts which exceed the chassis points cannot be picked.
	private void SelectTurret(string turret)
	{
		if (this.Fits(this.chassis, turret, this.options))
			this.turret = turret;
	}

	// A chassis too small for the design starts over with the cheapest turret and no modifiers.
	private void SelectChassis(ActorInfo chassis)
	{
		this.chassis = chassis;

		if (this.Fits(chassis, this.turret, this.options))
			return;

		this.options.Clear();
		this.turret = this.CheapestTurret();
	}

	private ConstructibleDesign? Design()
	{
		return this.chassis == null || this.turret == null ? null : ConstructibleDesign.Create(this.chassis, this.turret, this.options);
	}

	private bool CanStore(ActorInfo slot)
	{
		return !this.queue.Designs.IsInProduction(slot.Name);
	}

	// The designer docks left of all factory columns, whichever factory it designs for.
	private int Anchor =>
		this.column.Parent.Children.OfType<ProductionPaletteColumnWidget>()
			.Select(column => column.RenderBounds.X)
			.DefaultIfEmpty(this.column.RenderBounds.X)
			.Min();

	private Rectangle ArrowBounds(Rectangle slot)
	{
		return new(this.Anchor - ConstructibleDesignerWidget.ArrowWidth, slot.Y, ConstructibleDesignerWidget.ArrowWidth, slot.Height);
	}

	private void ShowTooltip(Entry? entry)
	{
		if (entry == this.hovered)
			return;

		this.hovered = entry;
		this.ingameUi.Tooltip.Visible = entry != null;

		if (entry == null)
			return;

		this.ingameUi.Tooltip.TooltipTitle = entry.Title;
		this.ingameUi.Tooltip.TooltipText = entry.Text;
		this.ingameUi.Tooltip.Bounds.X = entry.Bounds.X;
		this.ingameUi.Tooltip.Bounds.Y = entry.Bounds.Y + ConstructibleDesignerWidget.Size / 2;
	}

	public override void Tick()
	{
		// The factory is gone or its column was rebuilt.
		if (this.column.Parent == null)
		{
			this.Close();

			return;
		}

		this.DropLockedParts();

		// The buttons flow down below the designer button, and into the next column to the left when the screen ends.
		var anchor = this.Anchor;
		var right = anchor - ConstructibleDesignerWidget.ArrowWidth;
		var top = this.column.RenderBounds.Y + ConstructibleDesignerWidget.Size;
		var rows = Math.Max(1, (Game.Renderer.Resolution.Height - top) / ConstructibleDesignerWidget.Size);
		var columnIndex = 0;
		var row = 0;
		var group = 0;

		foreach (var entry in this.entries)
		{
			if (!entry.IsEnabled())
			{
				entry.Bounds = Rectangle.Empty;

				continue;
			}

			if (entry.Group != group || row == rows)
			{
				columnIndex++;
				row = 0;
				group = entry.Group;
			}

			entry.Bounds = new(
				right - (columnIndex + 1) * ConstructibleDesignerWidget.Size,
				top + row * ConstructibleDesignerWidget.Size,
				ConstructibleDesignerWidget.Size,
				ConstructibleDesignerWidget.Size
			);

			row++;
		}

		var visible = this.entries.Where(entry => entry.Bounds != Rectangle.Empty).ToArray();
		var left = visible.Select(entry => entry.Bounds.X).DefaultIfEmpty(right).Min();
		var bottom = visible.Select(entry => entry.Bounds.Bottom).DefaultIfEmpty(top).Max();

		foreach (var (_, bounds) in this.column.VisibleSlots())
			bottom = Math.Max(bottom, bounds.Bottom);

		left = Math.Min(left, anchor - ConstructibleDesignerWidget.SummaryColumns * ConstructibleDesignerWidget.Size);
		this.Bounds = new(left, this.column.RenderBounds.Y, anchor - left, bottom - this.column.RenderBounds.Y);
	}

	public override bool HandleKeyPress(KeyInput e)
	{
		if (e.Event != KeyInputEvent.Down || e.IsRepeat || e.Key != Keycode.ESCAPE || e.Modifiers != Modifiers.None)
			return false;

		this.Close();

		return true;
	}

	public override bool HandleMouseInput(MouseInput mi)
	{
		this.mouse = mi.Location;

		if (!this.RenderBounds.Contains(mi.Location))
		{
			this.ShowTooltip(null);

			return false;
		}

		var entry = this.entries.FirstOrDefault(entry => entry.Bounds != Rectangle.Empty && entry.Bounds.Contains(mi.Location));
		this.ShowTooltip(entry);

		if (mi.Event != MouseInputEvent.Down)
			return true;

		if (entry != null)
		{
			if (mi.Button == MouseButton.Left)
			{
				Game.Sound.PlayNotification(this.world.Map.Rules, null, "Sounds", "ClickSound", null);
				entry.OnClick();
			}

			return true;
		}

		foreach (var (slot, bounds) in this.column.VisibleSlots())
		{
			if (!this.ArrowBounds(bounds).Contains(mi.Location) || !this.CanStore(slot))
				continue;

			// Left stores the design, right empties the slot.
			var design = mi.Button == MouseButton.Left ? this.Design() : null;

			if (mi.Button == MouseButton.Left && design == null)
				break;

			Game.Sound.PlayNotification(this.world.Map.Rules, null, "Sounds", "ClickSound", null);
			this.world.IssueOrder(ConstructibleDesigns.Order(this.queue.Actor, slot.Name, design));

			break;
		}

		return true;
	}

	public override void Draw()
	{
		var font = Game.Renderer.Fonts["Bold"];
		var selected = this.parts.Where(part => part.Id == this.turret || this.options.Contains(part.Id)).ToArray();
		var available = this.chassis?.TraitInfo<ConstructibleChassisInfo>().Points ?? 0;
		var used = selected.Sum(part => part.Points);

		var summary = FluentProvider.GetMessage(
			ConstructibleDesignerWidget.SummaryLabel,
			"used",
			used,
			"available",
			available,
			"cost",
			(this.chassis?.TraitInfoOrDefault<ValuedInfo>()?.Cost ?? 0) + selected.Sum(part => part.Cost)
		);

		var summarySize = font.Measure(summary);

		var summaryBounds = new Rectangle(
			this.Anchor - ConstructibleDesignerWidget.SummaryColumns * ConstructibleDesignerWidget.Size,
			this.column.RenderBounds.Y,
			ConstructibleDesignerWidget.SummaryColumns * ConstructibleDesignerWidget.Size,
			ConstructibleDesignerWidget.Size
		);

		WidgetUtils.FillRectWithColor(summaryBounds, Color.Black);

		font.DrawText(
			summary,
			new int2(summaryBounds.X + (summaryBounds.Width - summarySize.X) / 2, summaryBounds.Y + (summaryBounds.Height - summarySize.Y) / 2).ToVector2(),
			used > available ? Color.Red : Color.White
		);

		foreach (var entry in this.entries.Where(entry => entry.Bounds != Rectangle.Empty))
			this.DrawButton(entry);

		var design = this.Design();

		foreach (var (slot, bounds) in this.column.VisibleSlots())
		{
			var arrowBounds = this.ArrowBounds(bounds);
			var center = new int2(arrowBounds.X + arrowBounds.Width / 2, arrowBounds.Y + arrowBounds.Height / 2);
			var enabled = design != null && this.CanStore(slot);

			WidgetUtils.DrawSpriteCentered(this.arrow, this.ingameUi.Palette, (center + new int2(0, enabled && arrowBounds.Contains(this.mouse) ? 1 : 0)).ToVector2());

			if (!enabled)
				WidgetUtils.FillRectWithColor(arrowBounds, Color.FromArgb(128, 0, 0, 0));
		}
	}

	private void DrawButton(Entry entry)
	{
		var selected = entry.IsSelected();
		var center = new int2(entry.Bounds.X + entry.Bounds.Width / 2, entry.Bounds.Y + entry.Bounds.Height / 2);

		this.buttons.PlayFetchIndex(selected ? "unit-down" : "unit", () => 0);
		WidgetUtils.DrawSpriteCentered(this.buttons.Image, this.ingameUi.Palette, center.ToVector2());

		if (entry.Symbol != null)
			WidgetUtils.DrawSpriteCentered(entry.Symbol, this.ingameUi.Palette, (center + new int2(0, selected ? 1 : 0)).ToVector2());

		// Pressed buttons darken like the sidebar's.
		if (selected)
			WidgetUtils.FillRectWithColor(entry.Bounds, Color.FromArgb(128, 0, 0, 0));
	}
}
