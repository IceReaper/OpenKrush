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

using OpenRA.Mods.OpenKrush.Mechanics.LatePerformance;
using OpenRA.Mods.OpenKrush.Mechanics.Round4Performance;
using OpenRA.Mods.OpenKrush.Mechanics.Round5Performance;
namespace OpenRA.Mods.OpenKrush.Widgets.Ingame;

using Common.Traits;
using Common.Widgets;
using Graphics;
using OpenRA.Widgets;
using Primitives;
using Traits;

public class RadarWidget : Widget
{
	private const int Scale = 2;

	private readonly IngameUiWidget ingameUi;

	private readonly Sheet radarSheet;
	private readonly byte[] radarData;
	private readonly Sprite terrainSprite;
	private readonly Sprite shroudSprite;

	private bool useStanceColor;

	public PlayerRelationship ShowStances { get; set; }

	public RadarWidget(IngameUiWidget ingameUi)
	{
		this.ingameUi = ingameUi;

		this.radarSheet = new(SheetType.BGRA, new Size(ingameUi.World.Map.MapSize.X, ingameUi.World.Map.MapSize.Y * 2).NextPowerOf2());
		this.radarSheet.CreateBuffer();
		this.radarData = this.radarSheet.GetData();

		this.terrainSprite = new(this.radarSheet, new(0, 0, ingameUi.World.Map.MapSize.X, ingameUi.World.Map.MapSize.Y), TextureChannel.RGBA);

		this.shroudSprite = new(
			this.radarSheet,
			new(0, ingameUi.World.Map.MapSize.Y, ingameUi.World.Map.MapSize.X, ingameUi.World.Map.MapSize.Y),
			TextureChannel.RGBA
		);

		this.DrawTerrain();
		this.Resize();
		this.Visible = false;
	}

	public override bool HandleKeyPress(KeyInput e)
	{
		if (e.Key != Game.ModData.Hotkeys["TogglePlayerStanceColor"].GetValue().Key || e.IsRepeat || e.Event != KeyInputEvent.Down)
			return false;

		this.useStanceColor = !this.useStanceColor;

		return true;
	}

	private void Resize()
	{
		this.Bounds = new(
			0,
			Game.Renderer.Resolution.Height - this.ingameUi.World.Map.MapSize.Y * RadarWidget.Scale,
			this.ingameUi.World.Map.MapSize.X * RadarWidget.Scale,
			this.ingameUi.World.Map.MapSize.Y * RadarWidget.Scale
		);
	}

	private void DrawTerrain()
	{
		// TODO instead of using this colors, try a correct thumbnail variant.
		for (var y = 0; y < this.ingameUi.World.Map.MapSize.Y; y++)
		for (var x = 0; x < this.ingameUi.World.Map.MapSize.X; x++)
		{
			var type = this.ingameUi.World.Map.Rules.TerrainInfo.GetTerrainInfo(this.ingameUi.World.Map.Tiles[new MPos(x, y)]);
			this.radarData[(y * this.radarSheet.Size.Width + x) * 4] = type.MinColor.B;
			this.radarData[(y * this.radarSheet.Size.Width + x) * 4 + 1] = type.MinColor.G;
			this.radarData[(y * this.radarSheet.Size.Width + x) * 4 + 2] = type.MinColor.R;
			this.radarData[(y * this.radarSheet.Size.Width + x) * 4 + 3] = 0xff;
		}
	}

	private void UpdateShroud()
	{
		RadarShroudPerformance.Update(this, ingameUi, radarSheet, radarData);
	}

	public override string GetCursor(int2 pos)
	{
		var cell =
			new MPos((pos.X - this.RenderBounds.X) / RadarWidget.Scale, (pos.Y - this.RenderBounds.Y) / RadarWidget.Scale).ToCPos(this.ingameUi.World.Map);

		var worldPixel = this.ingameUi.WorldRenderer.ScreenPxPosition(this.ingameUi.World.Map.CenterOfCell(cell));
		var location = this.ingameUi.WorldRenderer.Viewport.WorldToViewPx(worldPixel);
		var mi = new MouseInput { Location = location, Button = Game.Settings.Game.MouseButtonPreference.Action, Modifiers = Game.GetModifierKeys() };
		var cursor = this.ingameUi.World.OrderGenerator.GetCursor(this.ingameUi.World, cell, worldPixel, mi);

		return cursor ?? "default";
	}

	public override bool HandleMouseInput(MouseInput mi)
	{
		var cell =
			new MPos((mi.Location.X - this.RenderBounds.X) / RadarWidget.Scale, (mi.Location.Y - this.RenderBounds.Y) / RadarWidget.Scale).ToCPos(
				this.ingameUi.World.Map
			);

		var pos = this.ingameUi.World.Map.CenterOfCell(cell);

		if (mi.Event is MouseInputEvent.Down or MouseInputEvent.Move && mi.Button == Game.Settings.Game.MouseButtonPreference.Cancel)
			this.ingameUi.WorldRenderer.Viewport.Center(pos);

		if (mi.Event != MouseInputEvent.Down || mi.Button != Game.Settings.Game.MouseButtonPreference.Action)
			return true;

		var location = this.ingameUi.WorldRenderer.Viewport.WorldToViewPx(this.ingameUi.WorldRenderer.ScreenPxPosition(pos));

		var fakemi = new MouseInput
		{
			Event = MouseInputEvent.Down, Button = Game.Settings.Game.MouseButtonPreference.Action, Modifiers = mi.Modifiers, Location = location
		};

		var controller = Ui.Root.Get<WorldInteractionControllerWidget>("INTERACTION_CONTROLLER");
		controller.HandleMouseInput(fakemi);
		fakemi.Event = MouseInputEvent.Up;
		controller.HandleMouseInput(fakemi);

		return true;
	}

	public override void Draw()
	{
		UpdateShroud();
		Rectangle renderBounds = RenderBounds;
		WidgetUtils.FillRectWithColor(new Rectangle(renderBounds.X - 2, renderBounds.Y - 2, renderBounds.Width + 4, renderBounds.Height + 4), Color.White);
		RadarShroudPerformance.Commit(this, radarSheet);
		Game.Renderer.RgbaSpriteRenderer.DrawSprite(terrainSprite, (float3)new int2(renderBounds.X, renderBounds.Y), 2f);
		Game.Renderer.RgbaSpriteRenderer.DrawSprite(shroudSprite, (float3)new int2(renderBounds.X, renderBounds.Y), 2f);
		RadarPointBatch.Draw(this, ingameUi, renderBounds, useStanceColor, ShowStances);
		Game.Renderer.EnableScissor(renderBounds);
		Game.Renderer.RgbaColorRenderer.DrawRect((float3)(new int2(renderBounds.X, renderBounds.Y) + ingameUi.WorldRenderer.Viewport.TopLeft / 32 * 2), (float3)(new int2(renderBounds.X, renderBounds.Y) + ingameUi.WorldRenderer.Viewport.BottomRight / 32 * 2), 2f, Color.White);
		foreach (RadarPing ping in ingameUi.RadarPings.Pings)
		{
			if (ping.IsVisible())
			{
				MPos mPos = ingameUi.World.Map.CellContaining(ping.Position).ToMPos(ingameUi.World.Map.Grid.Type);
				float2[] vertices = ping.Points(new int2(renderBounds.X + mPos.U * 2, renderBounds.Y + mPos.V * 2)).ToArray();
				Game.Renderer.RgbaColorRenderer.DrawPolygon(vertices, 2f, ping.Color);
			}
		}

		Game.Renderer.DisableScissor();
	}

	public override void Removed()
	{
		RadarPointStream.Round13Release(this);
		RadarShroudPerformance.Removed(this);
		base.Removed();
	}
}
