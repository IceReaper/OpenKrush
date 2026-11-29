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

using OpenRA.Mods.OpenKrush.Mechanics.AutoGarrison;
namespace OpenRA.Mods.OpenKrush.Widgets.Ingame.Buttons;

using Common;
using Common.Traits;
using Common.Widgets;
using Graphics;
using Primitives;

public class ProductionItemButtonWidget : SidebarButtonWidget
{
	public string? Item;
	public string? Icon;
	public Action<MouseInput>? ClickedLeft;
	public Action<MouseInput>? ClickedRight;
	public Func<bool>? IsActive;
	public Func<bool>? IsFocused;
	public Func<int>? Progress;
	public Func<int>? Amount;

	private ActorPreviewWidget? actorPreviewWidget;
	private bool isHovered;
	private bool initialized;
	private Sprite? image;

	public ProductionItemButtonWidget(SidebarWidget sidebar)
		: base(sidebar, "unit")
	{
	}

	protected override bool HandleLeftClick(MouseInput mi)
	{
		this.ClickedLeft?.Invoke(mi);

		return true;
	}

	protected override bool HandleRightClick(MouseInput mi)
	{
		if (AutoGarrisonUI.RightClick(this, mi))
		{
			return true;
		}

		ClickedRight?.Invoke(mi);
		return true;
	}

	public override void MouseEntered()
	{
		base.MouseEntered();
		this.isHovered = true;
	}

	public override void MouseExited()
	{
		base.MouseExited();
		this.isHovered = false;
	}

	public override void Tick()
	{
		Active = IsActive?.Invoke() ?? false;
		if (actorPreviewWidget != null && isHovered)
		{
			actorPreviewWidget.Tick();
		}

		AutoGarrisonUI.Update(this);
	}

	public override void Draw()
	{
		base.Draw();
		if (Progress == null)
		{
			AutoGarrisonUI.Draw(this);
			return;
		}

		var progress = Progress();
		if (progress == -1)
		{
			AutoGarrisonUI.Draw(this);
			return;
		}

		var height = progress * 38 / 100;
		var offset = 38 - height;
		WidgetUtils.FillRectWithColor(new Rectangle(RenderBounds.X + 2, RenderBounds.Y + 4, 7, 42), Color.Black);
		WidgetUtils.FillRectWithColor(new Rectangle(RenderBounds.X + 3, RenderBounds.Y + 5, 5, 40), Sidebar.IngameUi.Palette.Palette.GetColor(10));
		WidgetUtils.FillRectWithColor(new Rectangle(RenderBounds.X + 4, RenderBounds.Y + 6, 3, 38), Sidebar.IngameUi.Palette.Palette.GetColor(8));
		WidgetUtils.FillRectWithColor(new Rectangle(RenderBounds.X + 4, RenderBounds.Y + 6 + offset, 3, height), Sidebar.IngameUi.Palette.Palette.GetColor(12));
		var amount = Amount?.Invoke() ?? 0;
		if (amount == -1)
		{
			Sidebar.Font.Round19PlayFrame("production", 10);
			WidgetUtils.DrawSpriteCentered(Sidebar.Font.Image, Sidebar.IngameUi.Palette, new int2(RenderBounds.X + 18, RenderBounds.Y + 40));
		}
		else if (amount > 1)
		{
			if (round19Amount != amount)
			{
				round19Amount = amount;
				round19AmountDigits = amount.ToString();
			}

			var digits = round19AmountDigits;
			for (var i = 0; i < digits.Length; i++)
			{
				Sidebar.Font.Round19PlayFrame("production", digits[i] - '0');
				WidgetUtils.DrawSpriteCentered(Sidebar.Font.Image, Sidebar.IngameUi.Palette, new int2(RenderBounds.X + 14 + i * 8, RenderBounds.Y + 40));
			}
		}

		AutoGarrisonUI.Draw(this);
	}

	public override void PrepareRenderables()
	{
		if (!this.initialized)
		{
			this.initialized = true;

			var actor = new Animation(this.Sidebar.IngameUi.World, this.Icon);

			if (actor.HasSequence("icon"))
			{
				actor.PlayFetchIndex("icon", () => 0);
				this.image = actor.Image;

				return;
			}

			if (this.actorPreviewWidget == null)
			{
				this.actorPreviewWidget = new(this.Sidebar.IngameUi.WorldRenderer) { Animate = true };

				this.actorPreviewWidget.SetPreview(
					this.Sidebar.IngameUi.World.Map.Rules.Actors[this.Item],
					new()
					{
						new FacingInit(WAngle.FromFacing(96)),
						new TurretFacingInit(WAngle.FromFacing(96)),
						new OwnerInit(this.Sidebar.IngameUi.World.LocalPlayer),
						new FactionInit(this.Sidebar.IngameUi.World.LocalPlayer.Faction.Name)
					}
				);

				/*
				// TODO implement per actor offsets
				// TODO implement per ui inner regions
				// TODO fix turret palettes!
				*/

				var factorX = this.Sidebar.ButtonArea.Width / (float)this.actorPreviewWidget.IdealPreviewSize.X;
				var factorY = this.Sidebar.ButtonArea.Height / (float)this.actorPreviewWidget.IdealPreviewSize.Y;

				if (factorX <= 1 && factorY <= 1)
				{
					var factor = Math.Max(factorX, factorY);
					this.actorPreviewWidget.GetScale = () => factor;
				}
			}
		}

		this.actorPreviewWidget?.PrepareRenderables();
	}

	protected override void DrawContents()
	{
		if (this.IsFocused?.Invoke() ?? false)
			WidgetUtils.FillRectWithColor(this.RenderBounds, Color.FromArgb(25, 255, 255, 255));

		if (this.image != null)
			WidgetUtils.DrawSpriteCentered(this.image, this.Sidebar.IngameUi.Palette, this.Center + new int2(0, this.Active ? 1 : 0));
		else
		{
			var previewWidget = this.actorPreviewWidget;

			if (previewWidget != null)
			{
				previewWidget.Bounds = this.RenderBounds;

				Game.Renderer.EnableScissor(
					new(
						this.RenderBounds.X + this.Sidebar.ButtonArea.X,
						this.RenderBounds.Y + this.Sidebar.ButtonArea.Y,
						this.Sidebar.ButtonArea.Width,
						this.Sidebar.ButtonArea.Height
					)
				);

				previewWidget.Draw();
			}

			Game.Renderer.DisableScissor();
		}
	}

	private int round19Amount;

	private string round19AmountDigits = string.Empty;
}
