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

namespace OpenRA.Mods.OpenKrush.Mechanics.Ui.Graphics;

using Common.Traits;
using Oil;
using OpenRA.Graphics;
using OpenRA.Traits;
using Primitives;
using Researching.Traits;
using Saboteurs.Traits;
using Traits;
using Veterancy.Traits;

public class StatusBar : IRenderable, IFinalizedRenderable
{
	private readonly Actor actor;
	private readonly AdvancedSelectionDecorationsInfo info;

	private readonly Health? health;
	private readonly SaboteurConquerable? saboteurs;
	private readonly SaboteurConquerableInfo? saboteursInfo;
	private readonly Func<(int Boxes, int Filled)>? boxes;
	private readonly IHaveOil? oil;
	private readonly Researchable? researchable;
	private readonly Veterancy? veteran;
	private readonly VeterancyInfo? veteranInfo;

	public StatusBar(Actor actor, AdvancedSelectionDecorationsInfo info)
	{
		this.actor = actor;
		this.info = info;

		var isAlly = actor.Owner.IsAlliedWith(actor.World.LocalPlayer);

		this.health = actor.TraitOrDefault<Health>();
		this.saboteurs = isAlly ? actor.TraitOrDefault<SaboteurConquerable>() : null;
		this.saboteursInfo = actor.Info.TraitInfoOrDefault<SaboteurConquerableInfo>();
		this.oil = actor.TraitOrDefault<IHaveOil>();

		// One box per seat, or per shot of a weapon with limited ammo like the bomber's, as KKnD2 shows them.
		// Cargo can depend on a condition, like on constructibles with an APC turret.
		if (isAlly && actor.TraitsImplementing<Cargo>().FirstOrDefault(cargo => !cargo.IsTraitDisabled) is { } cargo)
			this.boxes = () => (cargo.MaxWeight, cargo.Passengers.Sum(passenger => passenger.Info.TraitInfo<PassengerInfo>().Weight));
		else if (isAlly && actor.TraitOrDefault<AmmoPool>() is { } ammo)
			this.boxes = () => (ammo.Info.Ammo, ammo.CurrentAmmoCount);
		this.researchable = isAlly ? actor.TraitOrDefault<Researchable>() : null;
		this.veteran = actor.TraitOrDefault<Veterancy>();
		this.veteranInfo = actor.Info.TraitInfoOrDefault<VeterancyInfo>();
	}

	public WPos Pos => WPos.Zero;
	public int ZOffset => 0;
	public bool IsDecoration => true;

	public IRenderable WithZOffset(int newOffset)
	{
		return this;
	}

	public IRenderable OffsetBy(in WVec offset)
	{
		return this;
	}

	public IRenderable AsDecoration()
	{
		return this;
	}

	public IFinalizedRenderable PrepareRender(WorldRenderer wr)
	{
		return this;
	}

	public void Render(WorldRenderer wr)
	{
		if (this.health == null && this.saboteurs == null && this.boxes == null && this.oil == null && this.researchable == null)
			return;

		var bounds = this.actor.TraitOrDefault<IMouseBounds>().MouseoverBounds(this.actor, wr).BoundingRect;

		var thickness = this.info.BigVariant ? 4 : 3;

		var height = (this.health != null ? thickness : 0)
			+ (this.saboteurs != null ? thickness : 0)
			+ (this.boxes != null ? thickness : 0)
			+ (this.researchable != null ? thickness : 0)
			+ (this.oil != null ? thickness : 0)
			- 1;

		var width = this.info.Width == 0 ? bounds.Width : this.info.Width;

		this.DrawRect(
			wr,
			bounds,
			0,
			-height - 4,
			width,
			height + 4,
			this.veteran is { Level: > 0 } && this.veteranInfo != null ? this.veteranInfo.Levels[this.veteran.Level - 1] : Color.FromArgb(255, 206, 206, 206)
		);

		this.DrawRect(wr, bounds, 1, -height - 3, width - 2, height + 2, Color.FromArgb(255, 16, 16, 16));

		var current = 0;

		if (this.health != null)
		{
			var progress = (width - 4) * this.health.HP / this.health.MaxHP;

			this.DrawRect(wr, bounds, 2, -height - 2, width - 4, 1, Color.FromArgb(255, 206, 206, 206));
			this.DrawRect(wr, bounds, 2, -height - 1, width - 4, thickness - 2, Color.FromArgb(255, 49, 49, 49));

			switch (this.health.DamageState)
			{
				case DamageState.Undamaged:
					this.DrawRect(wr, bounds, 2, -height - 2, progress, 1, Color.FromArgb(255, 0, 255, 0));
					this.DrawRect(wr, bounds, 2, -height - 1, progress, thickness - 2, Color.FromArgb(255, 0, 181, 0));

					break;

				case DamageState.Light:
					this.DrawRect(wr, bounds, 2, -height - 2, progress, 1, Color.FromArgb(255, 255, 255, 0));
					this.DrawRect(wr, bounds, 2, -height - 1, progress, thickness - 2, Color.FromArgb(255, 141, 184, 28));

					break;

				case DamageState.Medium:
					this.DrawRect(wr, bounds, 2, -height - 2, progress, 1, Color.FromArgb(255, 255, 156, 0));
					this.DrawRect(wr, bounds, 2, -height - 1, progress, thickness - 2, Color.FromArgb(255, 178, 122, 51));

					break;

				case DamageState.Heavy:
					this.DrawRect(wr, bounds, 2, -height - 2, progress, 1, Color.FromArgb(255, 230, 0, 0));
					this.DrawRect(wr, bounds, 2, -height - 1, progress, thickness - 2, Color.FromArgb(255, 123, 0, 0));

					break;

				case DamageState.Critical:
					this.DrawRect(wr, bounds, 2, -height - 2, progress, 1, Color.FromArgb(255, 123, 0, 0));
					this.DrawRect(wr, bounds, 2, -height - 1, progress, thickness - 2, Color.FromArgb(255, 82, 0, 0));

					break;

				case DamageState.Dead:
					break;

				default:
					throw new ArgumentOutOfRangeException(Enum.GetName(this.health.DamageState));
			}

			current += thickness;
		}

		if (this.saboteurs != null && this.saboteursInfo != null)
		{
			var progress = (width - 4) * this.saboteurs.Population / this.saboteursInfo.MaxPopulation;

			this.DrawRect(wr, bounds, 2, -height - 2 + current, width - 4, 1, Color.FromArgb(255, 206, 206, 206));
			this.DrawRect(wr, bounds, 2, -height - 1 + current, width - 4, thickness - 2, Color.FromArgb(255, 49, 49, 49));

			this.DrawRect(wr, bounds, 2, -height - 2 + current, progress, 1, Color.FromArgb(255, 230, 0, 0));
			this.DrawRect(wr, bounds, 2, -height - 1 + current, progress, thickness - 2, Color.FromArgb(255, 123, 0, 0));

			for (var i = 1; i < this.saboteursInfo.MaxPopulation; i++)
			{
				this.DrawRect(
					wr,
					bounds,
					2 + (width - 4) * i / this.saboteursInfo.MaxPopulation,
					-height - 2 + current,
					1,
					thickness - 1,
					Color.FromArgb(255, 16, 16, 16)
				);
			}

			current += thickness;
		}

		// Like the saboteurs on buildings.
		if (this.boxes != null)
		{
			var (seats, occupied) = this.boxes();
			var progress = (width - 4) * occupied / seats;

			this.DrawRect(wr, bounds, 2, -height - 2 + current, width - 4, 1, Color.FromArgb(255, 206, 206, 206));
			this.DrawRect(wr, bounds, 2, -height - 1 + current, width - 4, thickness - 2, Color.FromArgb(255, 49, 49, 49));

			this.DrawRect(wr, bounds, 2, -height - 2 + current, progress, 1, Color.FromArgb(255, 255, 230, 0));
			this.DrawRect(wr, bounds, 2, -height - 1 + current, progress, thickness - 2, Color.FromArgb(255, 165, 140, 0));

			for (var i = 1; i < seats; i++)
				this.DrawRect(wr, bounds, 2 + (width - 4) * i / seats, -height - 2 + current, 1, thickness - 1, Color.FromArgb(255, 16, 16, 16));

			current += thickness;
		}

		if (this.researchable is { MaxLevel: > 0 })
		{
			var segments = this.researchable.MaxLevel + this.researchable.LimitedLevels;
			var progress = (width - 4) * this.researchable.Level / segments;
			var unavailable = (width - 4) * this.researchable.LimitedLevels / segments;

			this.DrawRect(wr, bounds, 2, -height - 2 + current, width - 4, 1, Color.FromArgb(255, 206, 206, 206));
			this.DrawRect(wr, bounds, 2, -height - 1 + current, width - 4, thickness - 2, Color.FromArgb(255, 49, 49, 49));

			this.DrawRect(wr, bounds, 2, -height - 2 + current, progress, 1, Color.FromArgb(255, 0, 165, 255));
			this.DrawRect(wr, bounds, 2, -height - 1 + current, progress, thickness - 2, Color.FromArgb(255, 0, 66, 255));

			this.DrawRect(wr, bounds, width - 2 - unavailable, -height - 2 + current, unavailable, thickness, Color.FromArgb(255, 16, 16, 16));

			for (var i = 1; i < segments; i++)
				this.DrawRect(wr, bounds, 2 + (width - 4) * i / segments, -height - 2 + current, 1, thickness - 1, Color.FromArgb(255, 16, 16, 16));

			current += thickness;
		}

		if (this.oil == null)
			return;

		var oilProgress = (width - 4) * this.oil.Current / this.oil.Maximum;

		this.DrawRect(wr, bounds, 2, -height - 2 + current, width - 4, 1, Color.FromArgb(255, 206, 206, 206));
		this.DrawRect(wr, bounds, 2, -height - 1 + current, width - 4, thickness - 2, Color.FromArgb(255, 49, 49, 49));

		this.DrawRect(wr, bounds, 2, -height - 2 + current, oilProgress, 1, Color.FromArgb(255, 0, 165, 255));
		this.DrawRect(wr, bounds, 2, -height - 1 + current, oilProgress, thickness - 2, Color.FromArgb(255, 0, 66, 255));
	}

	private void DrawRect(WorldRenderer wr, Rectangle bounds, int x, int y, int w, int h, Color c)
	{
		var width = this.info.Width == 0 ? bounds.Width : this.info.Width;
		var origin = bounds.Location + this.info.Offset + new int2((bounds.Width - width) / 2, 0);

		// Both corners go through WorldToViewPx: the viewport scale is the zoom divided by the UI scale.
		var topLeft = wr.Viewport.WorldToViewPx(origin + new int2(x, y));
		var bottomRight = wr.Viewport.WorldToViewPx(origin + new int2(x + w, y + h));

		Game.Renderer.RgbaColorRenderer.FillRect(new(topLeft.X, topLeft.Y, 0), new(bottomRight.X, bottomRight.Y, 0), c);
	}

	public void RenderDebugGeometry(WorldRenderer wr)
	{
	}

	public Rectangle ScreenBounds(WorldRenderer wr)
	{
		return Rectangle.Empty;
	}
}
