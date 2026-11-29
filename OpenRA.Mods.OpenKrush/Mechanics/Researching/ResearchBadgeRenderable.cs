// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.OpenKrush.Mechanics.Oil.Traits;
using OpenRA.Mods.OpenKrush.Mechanics.Researching.Traits;
using OpenRA.Mods.OpenKrush.Mechanics.Saboteurs.Traits;
using OpenRA.Mods.OpenKrush.Mechanics.Ui.Traits;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.Researching;

public sealed class ResearchBadgeRenderable : IRenderable, IFinalizedRenderable
{
	private readonly Actor actor;

	private readonly Researchable research;

	private readonly Player viewer;

	public ResearchBadgeRenderable(Actor actor, Researchable research, Player viewer, bool expanded)
	{
		this.actor = actor;
		this.research = research;
		this.viewer = viewer;
	}

	public WPos Pos
	{
		get
		{
			return actor.CenterPosition;
		}
	}

	public int ZOffset
	{
		get
		{
			return 0;
		}
	}

	public bool IsDecoration
	{
		get
		{
			return true;
		}
	}

	public IRenderable WithZOffset(int offset)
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

	public void RenderDebugGeometry(WorldRenderer wr)
	{
	}

	public Rectangle ScreenBounds(WorldRenderer wr)
	{
		return Rectangle.Empty;
	}

	public void Render(WorldRenderer wr)
	{
		if (!ResearchCleanup.Live(research.ResearchedBy))
		{
			return;
		}
		IMouseBounds mouseBounds = actor.TraitOrDefault<IMouseBounds>();
		if (mouseBounds != null)
		{
			Rectangle boundingRect = mouseBounds.MouseoverBounds(actor, wr).BoundingRect;
			int2 int3 = wr.Viewport.WorldToViewPx(boundingRect.Location);
			bool flag = ResearchVisual.IsMine(viewer, research);
			Color color = ResearchVisual.Tint(research);
			SpriteFont spriteFont = Game.Renderer.Fonts["SmallBold"];
			string text = ResearchVisual.Label(viewer, research);
			int num = Math.Max(76, spriteFont.Measure(text).X + 22);
			int num2 = Math.Max(22, spriteFont.Measure(text).Y + 8);
			AdvancedSelectionDecorationsInfo advancedSelectionDecorationsInfo = actor.Info.TraitInfoOrDefault<AdvancedSelectionDecorationsInfo>() ?? new AdvancedSelectionDecorationsInfo();
			bool flag2 = actor.Owner.IsAlliedWith(actor.World.LocalPlayer);
			float nativeTop = ResearchVisual.NativeBandTop(rows: ((actor.TraitOrDefault<Health>() != null) ? 1 : 0) + ((flag2 && actor.TraitOrDefault<SaboteurConquerable>() != null) ? 1 : 0) + ((flag2 && actor.TraitOrDefault<Researchable>() != null) ? 1 : 0) + ((actor.TraitOrDefault<Drillrig>() != null || actor.TraitOrDefault<Tanker>() != null || actor.TraitOrDefault<OilPatch>() != null) ? 1 : 0), top: int3.Y, zoom: wr.Viewport.Zoom, info: advancedSelectionDecorationsInfo);
			float num3 = (float)int3.X + ((float)boundingRect.Width / 2f + (float)advancedSelectionDecorationsInfo.Offset.X) * wr.Viewport.Zoom - (float)num / 2f;
			float num4 = ResearchVisual.BadgeBottom(nativeTop) - (float)num2;
			RgbaColorRenderer rgbaColorRenderer = Game.Renderer.RgbaColorRenderer;
			rgbaColorRenderer.FillRect(new float3(num3, num4, 0f), new float3(num3 + (float)num, num4 + (float)num2, 0f), Color.FromArgb(230, 8, 14, 20));
			rgbaColorRenderer.DrawRect(new float3(num3, num4, 0f), new float3(num3 + (float)num, num4 + (float)num2, 0f), 1f, color);
			rgbaColorRenderer.FillRect(new float3(num3 + 2f, num4 + 2f, 0f), new float3(num3 + 5f, num4 + (float)num2 - 2f, 0f), color);
			if (flag)
			{
				rgbaColorRenderer.FillRect(new float3(num3 + 7f, num4 + 2f, 0f), new float3(num3 + 9f, num4 + (float)num2 - 2f, 0f), color);
			}
			spriteFont.DrawTextWithContrast(text, new float2(num3 + (float)((num - spriteFont.Measure(text).X) / 2), num4 + 2f), color, Color.Black, Color.Black, 1);
			float num5 = num3 + 12f;
			float num6 = num3 + (float)num - 4f;
			rgbaColorRenderer.FillRect(new float3(num5, num4 + (float)num2 - 5f, 0f), new float3(num6, num4 + (float)num2 - 2f, 0f), Color.FromArgb(255, 40, 50, 60));
			float num7 = num5 + (num6 - num5) * (float)ResearchVisual.Percent(research) / 100f;
			if (num7 > num5)
			{
				rgbaColorRenderer.FillRect(new float3(num5, num4 + (float)num2 - 5f, 0f), new float3(num7, num4 + (float)num2 - 2f, 0f), color);
			}
		}
	}

	IRenderable IRenderable.OffsetBy(in WVec offset)
	{
		return OffsetBy(in offset);
	}
}
