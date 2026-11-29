// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.OpenKrush.Mechanics.Round5Performance;
using OpenRA.Mods.OpenKrush.Widgets.Ingame;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.Round4Performance;

public sealed class RadarPointBatch
{

	private static readonly ConditionalWeakTable<RadarWidget, RadarPointBatch> cache = new ConditionalWeakTable<RadarWidget, RadarPointBatch>();

	public readonly List<(CPos, Color)> Cells = new List<(CPos, Color)>();

	public Vertex[] Vertices = new Vertex[1536];

	public int Count;

	private static RadarPointBatch Create(RadarWidget widget)
	{
		return new RadarPointBatch();
	}

	public void Append(int x, int y, Color color)
	{
		if (Count + 6 > Vertices.Length)
		{
			Array.Resize(ref Vertices, Vertices.Length * 2);
		}
		color = Util.PremultiplyAlpha(color);
		float s = (float)(int)color.R / 255f;
		float t = (float)(int)color.G / 255f;
		float u = (float)(int)color.B / 255f;
		float v = (float)(int)color.A / 255f;
		float3 xyz = new float3(x, y, 0f);
		float3 xyz2 = new float3(x + 2, y, 0f);
		float3 xyz3 = new float3(x + 2, y + 2, 0f);
		float3 xyz4 = new float3(x, y + 2, 0f);
		Vertices[Count++] = new Vertex(in xyz, s, t, u, v, 0f, 0f);
		Vertices[Count++] = new Vertex(in xyz2, s, t, u, v, 0f, 0f);
		Vertices[Count++] = new Vertex(in xyz3, s, t, u, v, 0f, 0f);
		Vertices[Count++] = new Vertex(in xyz3, s, t, u, v, 0f, 0f);
		Vertices[Count++] = new Vertex(in xyz4, s, t, u, v, 0f, 0f);
		Vertices[Count++] = new Vertex(in xyz, s, t, u, v, 0f, 0f);
	}

	public static RadarPointBatch Prepare(RadarWidget widget, IngameUiWidget ui, Rectangle bounds, bool stance, PlayerRelationship show)
	{
		RadarPointBatch value = cache.GetValue(widget, Create);
		value.Count = 0;
		World world = ui.World;
		Map map = world.Map;
		foreach (TraitPair<IRadarSignature> item in world.ActorsWithTrait<IRadarSignature>())
		{
			Actor actor = item.Actor;
			if (!actor.IsInWorld || actor.IsDead || world.ShroudObscures(actor.CenterPosition) || world.FogObscures(actor) || actor.Owner == null || (!show.HasRelationship(PlayerRelationship.Ally) && actor.Owner.RelationshipWith(world.LocalPlayer).HasRelationship(PlayerRelationship.Ally)) || (!show.HasRelationship(PlayerRelationship.Enemy) && actor.Owner.RelationshipWith(world.LocalPlayer).HasRelationship(PlayerRelationship.Enemy)))
			{
				continue;
			}
			value.Cells.Clear();
			item.Trait.PopulateRadarSignatureCells(actor, value.Cells);
			foreach (var cell in value.Cells)
			{
				if (map.Contains(cell.Item1))
				{
					MPos mPos = cell.Item1.ToMPos(map.Grid.Type);
					Color color = (stance ? Color.FromArgb(actor.Owner.PlayerRelationshipColor(actor).ToArgb()) : actor.Owner.Color);
					value.Append(bounds.X + mPos.U * 2, bounds.Y + mPos.V * 2, color);
				}
			}
		}
		return value;
	}

	public static void Draw(RadarWidget widget, IngameUiWidget ui, Rectangle bounds, bool stance, PlayerRelationship show)
	{
		RadarPointStream.Draw(widget, ui, bounds, stance, show);
	}
}
