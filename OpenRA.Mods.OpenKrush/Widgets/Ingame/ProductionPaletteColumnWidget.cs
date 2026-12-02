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
using Common.Traits;
using Common.Traits.Render;
using Common.Widgets;
using Graphics;
using Mechanics.Constructibles.Traits;
using Mechanics.Construction.Orders;
using Mechanics.Construction.Traits;
using OpenRA.Widgets;
using Primitives;

// TODO implement support for the colored bar with "jump-to-factory" (only if producer is not the player!)
public class ProductionPaletteColumnWidget : Widget
{
	[FluentReference("cost")]
	private const string TooltipCost = "label-production-tooltip-cost";

	[FluentReference("time")]
	private const string TooltipTime = "label-production-tooltip-time";

	[FluentReference]
	private const string DesignerTooltip = "button-constructible-designer-tooltip";

	private readonly SidebarWidget sidebar;
	public readonly ProductionQueue Queue;
	private ActorInfo[] buildableItems = Array.Empty<ActorInfo>();
	private int scrollOffset;
	private int visibleIcons;

	// Including the designer button above the items.
	private int rows;

	private ProductionItemButtonWidget? designerButton;
	private readonly Dictionary<string, Sprite[]> slotSprites = new();
	public ConstructibleDesignerWidget? Designer;

	public bool IsFocused;

	// Whether the column shows the constructible slots of the queue, or its other items.
	private readonly bool constructibles;

	public ProductionPaletteColumnWidget(SidebarWidget sidebar, ProductionQueue queue, bool constructibles)
	{
		this.sidebar = sidebar;
		this.constructibles = constructibles;
		this.Queue = queue;
		this.Bounds = new(0, 0, SidebarButtonWidget.Size, SidebarButtonWidget.Size);
	}

	public override bool HandleKeyPress(KeyInput e)
	{
		if (!this.IsFocused || e.IsRepeat || e.Event != KeyInputEvent.Down)
			return false;

		var items = this.Children.Where(child => child != this.designerButton).ToArray();
		var lastItem = Math.Min(12, items.Length);

		for (var i = 0; i < lastItem; i++)
		{
			if (e.Key != Game.ModData.Hotkeys[$"Production{i + 1:00}"].GetValue().Key)
				continue;

			((ProductionItemButtonWidget)items[i]).ClickedLeft?.Invoke(
				new(MouseInputEvent.Down, MouseButton.None, int2.Zero, int2.Zero, e.Modifiers, 0)
			);

			return true;
		}

		return false;
	}

	public override bool HandleMouseInput(MouseInput mi)
	{
		// TODO this whole block can be removed when arrows are widgets!
		if (!this.EventBounds.Contains(mi.Location))
			return false;

		switch (mi.Event)
		{
			case MouseInputEvent.Down when mi.Location.Y - this.EventBounds.Y < this.visibleIcons * SidebarButtonWidget.Size:
				return true;

			case MouseInputEvent.Down:
			{
				var arrow = (mi.Location.X - this.EventBounds.X) / (SidebarButtonWidget.Size / 2);

				switch (arrow)
				{
					case 0 when this.scrollOffset > 0:
						Game.Sound.PlayNotification(this.sidebar.IngameUi.World.Map.Rules, null, "Sounds", "ClickSound", null);
						this.scrollOffset--;

						break;

					case 1 when this.scrollOffset + this.visibleIcons < this.rows:
						Game.Sound.PlayNotification(this.sidebar.IngameUi.World.Map.Rules, null, "Sounds", "ClickSound", null);
						this.scrollOffset++;

						break;
				}

				break;
			}

			case MouseInputEvent.Scroll:
				this.scrollOffset = Math.Max(0, Math.Min(this.scrollOffset += mi.Delta.Y < 0 ? 1 : -1, this.rows - this.visibleIcons));

				break;

			case MouseInputEvent.Move:
				break;

			case MouseInputEvent.Up:
				break;

			default:
				throw new ArgumentOutOfRangeException(Enum.GetName(mi.Event));
		}

		return true;
	}

	public override void Tick()
	{
		// The original games order each column by fixed per-unit values, which the mods carry as BuildPaletteOrder.
		// Constructible slots show up without a design too, clicking an empty one opens the designer.
		var items = this.constructibles && this.Queue is ConstructibleProductionQueue constructibleSlots
			? constructibleSlots.Slots()
			: this.Queue.BuildableItems().Where(item => !item.HasTraitInfo<ConstructibleSlotInfo>());
		this.buildableItems = items.OrderBy(item => item.TraitInfo<BuildableInfo>().BuildPaletteOrder).ToArray();

		if (this.constructibles && this.Queue is ConstructibleProductionQueue constructibleQueue && this.designerButton == null && this.buildableItems.Length > 0)
		{
			this.designerButton = new(this.sidebar)
			{
				Sprites = () => new[] { this.DesignerSymbol() },
				ClickedLeft = _ =>
				{
					if (this.Designer != null)
						this.Designer.Close();
					else
						this.Designer = ConstructibleDesignerWidget.Open(this, constructibleQueue, this.sidebar.IngameUi, this.sidebar);
				},
				IsActive = () => this.Designer != null,
				IsFocused = () => this.Parent.Children.Count > 1 && this.IsFocused,
				TooltipTitle = FluentProvider.GetMessage(ProductionPaletteColumnWidget.DesignerTooltip)
			};

			this.AddChild(this.designerButton);
		}

		var header = this.designerButton == null ? 0 : 1;
		this.rows = this.buildableItems.Length + header;

		this.visibleIcons = Math.Min((Game.Renderer.Resolution.Height - this.RenderBounds.Top) / SidebarButtonWidget.Size, this.rows);
		this.Bounds.Height = this.visibleIcons * SidebarButtonWidget.Size;

		if (this.visibleIcons < this.rows)
		{
			this.visibleIcons = (Game.Renderer.Resolution.Height - this.RenderBounds.Top - SidebarButtonWidget.Size / 2) / SidebarButtonWidget.Size;
			this.Bounds.Height = this.visibleIcons * SidebarButtonWidget.Size + SidebarButtonWidget.Size / 2;
		}

		this.scrollOffset = Math.Max(0, Math.Min(this.scrollOffset, this.rows - this.visibleIcons));

		var oldButtons = this.Children
			.Where(c => c is ProductionItemButtonWidget && c != this.designerButton && this.buildableItems.All(b => b.Name != ((ProductionItemButtonWidget)c).Item))
			.ToArray();

		foreach (var oldButton in oldButtons)
			this.Children.Remove(oldButton);

		for (var i = 0; i < this.buildableItems.Length; i++)
		{
			var buildableItem = this.buildableItems[i];

			var button = this.Children.FirstOrDefault(c => c is ProductionItemButtonWidget widget && widget != this.designerButton && widget.Item == buildableItem.Name);

			if (button == null)
			{
				bool IsActive()
				{
					if (this.Queue is not SelfConstructingProductionQueue)
						return this.Queue.AllQueued().Any(item => item.Item.Equals(buildableItem.Name));

					return this.sidebar.IngameUi.World.OrderGenerator is PlaceSpecificBuildingOrderGenerator pbog && pbog.Name == buildableItem.Name;
				}

				var valued = buildableItem.TraitInfoOrDefault<ValuedInfo>();

				var buildTime = WidgetUtils.FormatTime(
					buildableItem.TraitInfoOrDefault<BuildableInfo>().BuildDuration,
					false,
					this.sidebar.IngameUi.World.Timestep
				);

				var description = buildableItem.TraitInfoOrDefault<TooltipDescriptionInfo>();
				var icon = buildableItem.TraitInfoOrDefault<RenderSpritesInfo>();

				button = new ProductionItemButtonWidget(this.sidebar)
				{
					Item = buildableItem.Name,
					Icon = icon.Image ?? buildableItem.Name,
					Progress = () =>
					{
						if (this.Queue is SelfConstructingProductionQueue)
							return -1;

						var queued = this.Queue.AllQueued().FirstOrDefault(q => q.Item == buildableItem.Name);

						return queued == null ? -1 : (queued.TotalTime - queued.RemainingTime) * 100 / queued.TotalTime;
					},
					Amount = () =>
					{
						var queued = this.Queue.AllQueued().Where(q => q.Item == buildableItem.Name).ToArray();

						return queued.FirstOrDefault()?.Infinite ?? false ? -1 : queued.Length;
					},
					ClickedLeft = mi =>
					{
						// Empty slots are filled with the designer.
						if (this.constructibles && this.Queue is ConstructibleProductionQueue designs && designs.Design(buildableItem) == null)
							return;

						var count = mi.Modifiers.HasModifier(Modifiers.Shift) ? 5 :
							mi.Modifiers.HasModifier(Modifiers.Ctrl) ? 11 : 1;

						var actor = this.sidebar.IngameUi.World.Map.Rules.Actors[buildableItem.Name];

						if (actor.HasTraitInfo<BuildingInfo>())
						{
							if (IsActive())
								this.sidebar.IngameUi.World.CancelInputMode();
							else
							{
								this.sidebar.IngameUi.World.OrderGenerator = new PlaceSpecificBuildingOrderGenerator(
									this.Queue,
									buildableItem.Name,
									this.sidebar.IngameUi.WorldRenderer
								);
							}
						}
						else
							this.sidebar.IngameUi.World.IssueOrder(Order.StartProduction(this.Queue.Actor, buildableItem.Name, count));
					},
					ClickedRight = mi =>
					{
						var count = mi.Modifiers.HasModifier(Modifiers.Shift) ? 5 :
							mi.Modifiers.HasModifier(Modifiers.Ctrl) ? 11 : 1;

						this.sidebar.IngameUi.World.IssueOrder(Order.CancelProduction(this.Queue.Actor, buildableItem.Name, count));
					},
					IsActive = IsActive,
					// Empty slots are plain buttons, only a design which became unavailable is dimmed.
					IsDisabled = () => (!this.constructibles || ((ConstructibleProductionQueue)this.Queue).Design(buildableItem) != null)
						&& this.Queue.BuildableItems().All(item => item != buildableItem),
					Sprites = this.constructibles && this.Queue is ConstructibleProductionQueue slotQueue ? () => this.SlotSprites(slotQueue, buildableItem) : null,
					IsFocused = () => this.Parent.Children.Count > 1 && this.IsFocused,
					TooltipTitle = FluentProvider.GetMessage(buildableItem.TraitInfoOrDefault<TooltipInfo>().Name),
					TooltipText = string.Join(
						"\n",
						new[]
						{
							valued == null ? null : FluentProvider.GetMessage(ProductionPaletteColumnWidget.TooltipCost, "cost", valued.Cost),
							FluentProvider.GetMessage(ProductionPaletteColumnWidget.TooltipTime, "time", buildTime),
							description == null ? null : FluentProvider.GetMessage(description.Description)
						}.Where(line => line != null)
					)
				};

				this.AddChild(button);
			}

			if (this.constructibles && this.Queue is ConstructibleProductionQueue slots)
				this.DescribeSlot((ProductionItemButtonWidget)button, buildableItem, slots);

			var row = i + header;

			ProductionPaletteColumnWidget.Place(button, row - this.scrollOffset, this.visibleIcons);
		}

		if (this.designerButton != null)
			ProductionPaletteColumnWidget.Place(this.designerButton, -this.scrollOffset, this.visibleIcons);
	}

	private static void Place(Widget button, int position, int visibleIcons)
	{
		button.Visible = position >= 0 && position < visibleIcons;
		button.Bounds.Y = position * SidebarButtonWidget.Size;
	}

	private Sprite DesignerSymbol()
	{
		this.sidebar.Buttons.PlayFetchIndex("constructible-designer", () => 0);

		return this.sidebar.Buttons.Image;
	}

	// The slots in view, for the designer arrows next to them.
	public IEnumerable<(ActorInfo Slot, Rectangle Bounds)> VisibleSlots()
	{
		return this.Children.OfType<ProductionItemButtonWidget>()
			.Where(button => button != this.designerButton && button.Visible && button.Item != null)
			.Select(button => (this.sidebar.IngameUi.World.Map.Rules.Actors[button.Item!], button.RenderBounds));
	}

	// A slot shows its design as the chassis half next to the turret half, empty slots show nothing.
	private Sprite[] SlotSprites(ConstructibleProductionQueue queue, ActorInfo slot)
	{
		if (queue.Design(slot) is not { } design)
			return Array.Empty<Sprite>();

		var key = design.ToString();

		if (this.slotSprites.TryGetValue(key, out var sprites))
			return sprites;

		var animation = new Animation(this.sidebar.IngameUi.World, design.Chassis.TraitInfo<RenderSpritesInfo>().Image ?? design.Chassis.Name);

		sprites = new[] { design.ChassisInfo.Icon, design.Turret.Icon }.OfType<string>()
			.Where(animation.HasSequence)
			.Select(
				sequence =>
				{
					animation.PlayFetchIndex(sequence, () => 0);

					return animation.Image;
				}
			)
			.ToArray();

		this.slotSprites[key] = sprites;

		return sprites;
	}

	// A slot shows its current design, which changes in the designer.
	private void DescribeSlot(ProductionItemButtonWidget button, ActorInfo slot, ConstructibleProductionQueue queue)
	{
		if (queue.Design(slot) is not { } design)
		{
			button.TooltipTitle = null;
			button.TooltipText = null;

			return;
		}

		button.TooltipTitle = $"{FluentProvider.GetMessage(design.ChassisInfo.Name)} {FluentProvider.GetMessage(design.Turret.Name)}";

		button.TooltipText = string.Join(
			"\n",
			new[]
			{
				FluentProvider.GetMessage(ProductionPaletteColumnWidget.TooltipCost, "cost", design.Cost),
				FluentProvider.GetMessage(
					ProductionPaletteColumnWidget.TooltipTime,
					"time",
					WidgetUtils.FormatTime(design.BuildDuration, false, this.sidebar.IngameUi.World.Timestep)
				),
				design.Options.Length == 0 ? null : string.Join(", ", design.Options.Select(option => FluentProvider.GetMessage(option.Name)))
			}.Where(line => line != null)
		);
	}

	public override void Draw()
	{
		// TODO this whole block can be removed when arrows are widgets!
		if (this.visibleIcons >= this.rows)
			return;

		var position = new int2(
			this.RenderBounds.X + SidebarButtonWidget.Size / 4,
			this.RenderBounds.Y + SidebarButtonWidget.Size / 4 + this.visibleIcons * SidebarButtonWidget.Size
		);

		this.sidebar.Buttons.PlayFetchIndex("button-small", () => 0);
		WidgetUtils.DrawSpriteCentered(this.sidebar.Buttons.Image, this.sidebar.IngameUi.Palette, position.ToVector2());
		this.sidebar.Buttons.PlayFetchIndex("button-small-down", () => 0);
		WidgetUtils.DrawSpriteCentered(this.sidebar.Buttons.Image, this.sidebar.IngameUi.Palette, position.ToVector2());

		if (this.scrollOffset == 0)
		{
			WidgetUtils.FillRectWithColor(
				new(
					this.RenderBounds.X,
					this.RenderBounds.Y + this.visibleIcons * SidebarButtonWidget.Size,
					SidebarButtonWidget.Size / 2,
					SidebarButtonWidget.Size / 2
				),
				Color.FromArgb(128, 0, 0, 0)
			);
		}

		this.sidebar.Buttons.PlayFetchIndex("button-small", () => 0);
		WidgetUtils.DrawSpriteCentered(this.sidebar.Buttons.Image, this.sidebar.IngameUi.Palette, (position + new int2(SidebarButtonWidget.Size / 2, 0)).ToVector2());
		this.sidebar.Buttons.PlayFetchIndex("button-small-up", () => 0);
		WidgetUtils.DrawSpriteCentered(this.sidebar.Buttons.Image, this.sidebar.IngameUi.Palette, (position + new int2(SidebarButtonWidget.Size / 2, 0)).ToVector2());

		if (this.scrollOffset + this.visibleIcons == this.rows)
		{
			WidgetUtils.FillRectWithColor(
				new(
					this.RenderBounds.X + SidebarButtonWidget.Size / 2,
					this.RenderBounds.Y + this.visibleIcons * SidebarButtonWidget.Size,
					SidebarButtonWidget.Size / 2,
					SidebarButtonWidget.Size / 2
				),
				Color.FromArgb(128, 0, 0, 0)
			);
		}
	}
}
