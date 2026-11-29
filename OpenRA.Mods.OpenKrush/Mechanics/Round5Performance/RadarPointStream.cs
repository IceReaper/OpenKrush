// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using OpenRA.Graphics;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Traits.Radar;
using OpenRA.Mods.OpenKrush.Mechanics.Round4Performance;
using OpenRA.Mods.OpenKrush.Widgets.Ingame;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.Round5Performance;

public sealed class RadarPointStream
{

	private struct Round15Blip
	{
		public Actor Actor;

		public IRadarSignature Trait;

		public AppearsOnRadar Signature;

		public Mobile Mobile;

		public bool UsesLocation;

		public (CPos, SubCell)[] FixedFootprint;

		public int OutputOffset;

		public int PointCount;

		public CPos First;

		public CPos Second;

		public bool HasSecond;

		public Color Color;

		public ulong round18ViewStamp;

		public WPos round18Center;

		public PPos round18Projected;

		public bool round18Explored;

		public Round18RadarVisibility round18FogMode;
	}

	private struct Round15PlayerStyle
	{
		public bool Visible;

		public bool HasColor;

		public Color Color;
	}

	private static readonly ConditionalWeakTable<RadarWidget, RadarPointStream> cache = new ConditionalWeakTable<RadarWidget, RadarPointStream>();

	private readonly List<(CPos, Color)> cells = new List<(CPos, Color)>();

	private readonly List<(int, int, Color)> previous = new List<(int, int, Color)>();

	public readonly RadarPointBatch Batch = new RadarPointBatch();

	private World round10World;

	private Player round10RenderPlayer;

	private Player round10LocalPlayer;

	private Rectangle round10Bounds;

	private PlayerRelationship round10Show;

	private int round10Tick;

	private int round10Revision;

	private int round10ShroudHash;

	private bool round10ShroudDisabled;

	private bool round10Stance;

	private bool round10Reusable;

	private IVertexBuffer<Vertex> round13Buffer;

	private int round13Capacity;

	private bool round13Dirty;

	private List<Round15Blip> round15Blips;

	private List<Round15Blip> round15PreviousBlips;

	private Dictionary<Player, Round15PlayerStyle> round15Styles;

	private World round15RosterWorld;

	private long round15RosterVersion;

	private bool round15Reusable;

	private Shroud round18ViewerShroud;

	private long round18ExplorationRevision;

	private bool round18ShroudDisabled;

	private ulong round18ViewStamp;

	public void Begin()
	{
		Batch.Count = 0;
	}

	public void Append(int x, int y, Color color)
	{
		int num = Batch.Count / 6;
		if (num < previous.Count)
		{
			(int, int, Color) tuple = previous[num];
			if (tuple.Item1 == x && tuple.Item2 == y && tuple.Item3.Equals(color))
			{
				Batch.Count += 6;
				return;
			}
			previous[num] = (x, y, color);
		}
		else
		{
			previous.Add((x, y, color));
		}
		Batch.Append(x, y, color);
		round13Dirty = true;
	}

	public void Finish()
	{
		int num = Batch.Count / 6;
		if (previous.Count > num)
		{
			previous.RemoveRange(num, previous.Count - num);
		}
	}

	public void End()
	{
		Finish();
		if (Batch.Count != 0)
		{
			if (round13Buffer == null || Batch.Count > round13Capacity)
			{
				int length = Batch.Vertices.Length;
				IVertexBuffer<Vertex> vertexBuffer = Game.Renderer.CreateVertexBuffer(length);
				IVertexBuffer<Vertex> vertexBuffer2 = round13Buffer;
				round13Buffer = vertexBuffer;
				round13Capacity = length;
				round13Dirty = true;
				vertexBuffer2?.Dispose();
			}
			if (round13Dirty)
			{
				Game.Renderer.Round13UploadRadarVertices(round13Buffer, Batch.Vertices, Batch.Count);
				round13Dirty = false;
			}
			Game.Renderer.RgbaSpriteRenderer.Round13DrawCachedColorBatch(round13Buffer, Batch.Count, BlendMode.Alpha);
		}
	}

	private static RadarPointStream Create(RadarWidget widget)
	{
		return new RadarPointStream();
	}

	public static void Draw(RadarWidget widget, IngameUiWidget ui, Rectangle bounds, bool stance, PlayerRelationship show)
	{
		Prepare(widget, ui, bounds, stance, show).End();
	}

	public static RadarPointStream Prepare(RadarWidget widget, IngameUiWidget ui, Rectangle bounds, bool stance, PlayerRelationship show)
	{
		RadarPointStream value = cache.GetValue(widget, Create);
		World world = ui.World;
		Player renderPlayer = world.RenderPlayer;
		Player localPlayer = world.LocalPlayer;
		Shroud shroud = renderPlayer?.Shroud;
		int num = shroud?.Hash ?? 0;
		bool flag = shroud?.Disabled ?? false;
		int worldTick = world.WorldTick;
		int num2 = world.Round10RenderRevision();
		if (value.round10Reusable && value.round10World == world && value.round10Tick == worldTick && value.round10Revision == num2 && value.round10RenderPlayer == renderPlayer && value.round10LocalPlayer == localPlayer && value.round10ShroudHash == num && value.round10ShroudDisabled == flag && value.round10Bounds == bounds && value.round10Stance == stance && value.round10Show == show && value.round15RosterVersion == world.ActorQueryVersion)
		{
			return value;
		}
		if (value.round15RosterWorld != world || value.round15RosterVersion != world.ActorQueryVersion)
		{
			value.Round15ReadRoster(world);
		}
		bool mayReuse = value.round10Reusable && value.round10World == world && value.round10Bounds == bounds;
		value.round10Reusable = false;
		value.Begin();
		if (value.round15Reusable)
		{
			value.Round15Fill(world, renderPlayer, localPlayer, bounds, stance, show, mayReuse);
		}
		else
		{
			value.Round15FillCustom(world, localPlayer, bounds, stance, show);
		}
		value.Finish();
		value.round10World = world;
		value.round10Tick = worldTick;
		value.round10Revision = num2;
		value.round10RenderPlayer = renderPlayer;
		value.round10LocalPlayer = localPlayer;
		value.round10ShroudHash = num;
		value.round10ShroudDisabled = flag;
		value.round10Bounds = bounds;
		value.round10Stance = stance;
		value.round10Show = show;
		value.round10Reusable = value.round15Reusable;
		return value;
	}

	internal static void Round13Release(RadarWidget widget)
	{
		if (cache.TryGetValue(widget, out var value))
		{
			cache.Remove(widget);
			value.round13Buffer?.Dispose();
			value.round13Buffer = null;
			value.round13Capacity = 0;
		}
	}

	private void Round15ReadRoster(World world)
	{
		bool flag = round15RosterWorld == world;
		round15RosterWorld = world;
		round15RosterVersion = world.ActorQueryVersion;
		List<Round15Blip> list = round15Blips ?? new List<Round15Blip>();
		List<Round15Blip> list2 = round15PreviousBlips ?? new List<Round15Blip>();
		list2.Clear();
		round15Reusable = true;
		int i = 0;
		foreach (TraitPair<IRadarSignature> item3 in world.ActorsWithTrait<IRadarSignature>())
		{
			if (flag)
			{
				for (; i < list.Count && list[i].Actor.ActorID < item3.Actor.ActorID; i++)
				{
				}
				if (i < list.Count && list[i].Actor == item3.Actor && list[i].Trait == item3.Trait)
				{
					Round15Blip item = list[i++];
					list2.Add(item);
					round15Reusable &= item.Trait is AppearsOnRadar appearsOnRadar && appearsOnRadar.Round10HasStableSignature();
					continue;
				}
			}
			Round15Blip item2 = new Round15Blip
			{
				Actor = item3.Actor,
				Trait = item3.Trait,
				OutputOffset = -1
			};
			if (item3.Trait is AppearsOnRadar appearsOnRadar2 && appearsOnRadar2.Round10HasStableSignature())
			{
				item2.UsesLocation = appearsOnRadar2.Info.UseLocation;
				if (item2.UsesLocation)
				{
					item2.Signature = appearsOnRadar2;
				}
				else
				{
					IOccupySpace occupiesSpace = item3.Actor.OccupiesSpace;
					if (occupiesSpace != null)
					{
						if (occupiesSpace.GetType() == typeof(Mobile))
						{
							item2.Mobile = (Mobile)occupiesSpace;
							item2.Signature = appearsOnRadar2;
						}
						else if (occupiesSpace.GetType() == typeof(Building))
						{
							item2.FixedFootprint = occupiesSpace.OccupiedCells();
							item2.Signature = appearsOnRadar2;
						}
					}
				}
			}
			else
			{
				round15Reusable = false;
			}
			list2.Add(item2);
		}
		round15Blips = list2;
		list.Clear();
		round15PreviousBlips = list;
	}

	private void Round15Fill(World world, Player renderPlayer, Player localPlayer, Rectangle bounds, bool stance, PlayerRelationship show, bool mayReuse)
	{
		Map map = world.Map;
		Shroud shroud = renderPlayer?.Shroud;
		if (shroud != null)
		{
			long num = shroud.Round17GetExplorationRevision();
			if (round18ViewerShroud != shroud || round18ExplorationRevision != num || round18ShroudDisabled != shroud.Disabled)
			{
				round18ViewerShroud = shroud;
				round18ExplorationRevision = num;
				round18ShroudDisabled = shroud.Disabled;
				round18ViewStamp++;
			}
		}
		bool fogEnabled = shroud?.FogEnabled ?? false;
		Dictionary<Player, Round15PlayerStyle> dictionary = round15Styles ?? (round15Styles = new Dictionary<Player, Round15PlayerStyle>());
		dictionary.Clear();
		bool flag = show.HasRelationship(PlayerRelationship.Ally);
		bool flag2 = show.HasRelationship(PlayerRelationship.Enemy);
		Player player = renderPlayer ?? localPlayer;
		Span<Round15Blip> span = CollectionsMarshal.AsSpan(round15Blips);
		for (int i = 0; i < span.Length; i++)
		{
			ref Round15Blip reference = ref span[i];
			Actor actor = reference.Actor;
			Player owner = actor.Owner;
			AppearsOnRadar signature = reference.Signature;
			if (!actor.IsInWorld || actor.IsDead || owner == null || (shroud != null && !Round18VisiblePoint(world, map, shroud, fogEnabled, ref reference)) || (signature != null && (signature.IsTraitDisabled || (player != null && !signature.Info.ValidRelationships.HasRelationship(owner.RelationshipWith(player))))))
			{
				reference.OutputOffset = -1;
				continue;
			}
			if (!dictionary.TryGetValue(owner, out var value))
			{
				PlayerRelationship r = ((!(flag & flag2)) ? owner.RelationshipWith(localPlayer) : PlayerRelationship.None);
				value.Visible = (flag || !r.HasRelationship(PlayerRelationship.Ally)) && (flag2 || !r.HasRelationship(PlayerRelationship.Enemy));
				dictionary.Add(owner, value);
			}
			if (!value.Visible)
			{
				reference.OutputOffset = -1;
				continue;
			}
			if (signature == null)
			{
				cells.Clear();
				reference.Trait.PopulateRadarSignatureCells(actor, cells);
				foreach (var cell in cells)
				{
					CPos item = cell.Item1;
					Color color = (stance ? Color.FromArgb(owner.PlayerRelationshipColor(actor).ToArgb()) : owner.Color);
					Round15AppendPoint(map, bounds, item, color);
				}
				continue;
			}
			Color color2;
			if (stance && actor.EffectiveOwner != null)
			{
				color2 = Color.FromArgb(owner.PlayerRelationshipColor(actor).ToArgb());
			}
			else
			{
				if (!value.HasColor)
				{
					value.Color = (stance ? Color.FromArgb(owner.PlayerRelationshipColor(actor).ToArgb()) : owner.Color);
					value.HasColor = true;
					dictionary[owner] = value;
				}
				color2 = value.Color;
			}
			CPos cPos = default;
			CPos cPos2 = default;
			bool flag3 = false;
			if (reference.UsesLocation)
			{
				cPos = actor.Location;
			}
			else if (reference.Mobile != null)
			{
				Mobile mobile = reference.Mobile;
				cPos2 = mobile.ToCell;
				cPos = mobile.FromCell;
				flag3 = cPos != cPos2 && !mobile.Info.LocomotorInfo.SharesCell;
				if (!flag3)
				{
					cPos = cPos2;
				}
			}
			int count = Batch.Count;
			if (mayReuse && reference.OutputOffset == count && reference.Color.Equals(color2) && (reference.FixedFootprint != null || (reference.First == cPos && reference.HasSecond == flag3 && (!flag3 || reference.Second == cPos2))))
			{
				Batch.Count += reference.PointCount;
				continue;
			}
			if (reference.FixedFootprint != null)
			{
				(CPos, SubCell)[] fixedFootprint = reference.FixedFootprint;
				for (int j = 0; j < fixedFootprint.Length; j++)
				{
					CPos item2 = fixedFootprint[j].Item1;
					Round15AppendPoint(map, bounds, item2, color2);
				}
			}
			else
			{
				Round15AppendPoint(map, bounds, cPos, color2);
				if (flag3)
				{
					Round15AppendPoint(map, bounds, cPos2, color2);
				}
			}
			reference.OutputOffset = count;
			reference.PointCount = Batch.Count - count;
			reference.First = cPos;
			reference.Second = cPos2;
			reference.HasSecond = flag3;
			reference.Color = color2;
		}
	}

	private void Round15AppendPoint(Map map, Rectangle bounds, CPos cell, Color color)
	{
		if (map.Contains(cell))
		{
			MPos mPos = cell.ToMPos(map.Grid.Type);
			Append(bounds.X + mPos.U * 2, bounds.Y + mPos.V * 2, color);
		}
	}

	private void Round15FillCustom(World world, Player localPlayer, Rectangle bounds, bool stance, PlayerRelationship show)
	{
		bool flag = show.HasRelationship(PlayerRelationship.Ally);
		bool flag2 = show.HasRelationship(PlayerRelationship.Enemy);
		Map map = world.Map;
		foreach (TraitPair<IRadarSignature> item in world.ActorsWithTrait<IRadarSignature>())
		{
			Actor actor = item.Actor;
			if (!actor.IsInWorld || actor.IsDead || world.ShroudObscures(actor.CenterPosition) || world.FogObscures(actor) || actor.Owner == null || (!flag && actor.Owner.RelationshipWith(localPlayer).HasRelationship(PlayerRelationship.Ally)) || (!flag2 && actor.Owner.RelationshipWith(localPlayer).HasRelationship(PlayerRelationship.Enemy)))
			{
				continue;
			}
			cells.Clear();
			item.Trait.PopulateRadarSignatureCells(actor, cells);
			foreach (var cell in cells)
			{
				if (map.Contains(cell.Item1))
				{
					MPos mPos = cell.Item1.ToMPos(map.Grid.Type);
					Color color = (stance ? Color.FromArgb(actor.Owner.PlayerRelationshipColor(actor).ToArgb()) : actor.Owner.Color);
					Append(bounds.X + mPos.U * 2, bounds.Y + mPos.V * 2, color);
				}
			}
		}
	}

	private bool Round18VisiblePoint(World world, Map map, Shroud shroud, bool fogEnabled, ref Round15Blip entry)
	{
		Actor actor = entry.Actor;
		WPos other = actor.CenterPosition;
		PPos pPos = entry.round18Projected;
		if (entry.round18ViewStamp == 0L || entry.round18Center != other)
		{
			pPos = map.ProjectedCellCovering(other);
			entry.round18Center = other;
		}
		if (entry.round18ViewStamp != round18ViewStamp || entry.round18Projected != pPos)
		{
			entry.round18Projected = pPos;
			entry.round18Explored = shroud.IsExplored(pPos);
			entry.round18ViewStamp = round18ViewStamp;
		}
		if (!entry.round18Explored)
		{
			return false;
		}
		if (entry.round18FogMode == Round18RadarVisibility.Unknown)
		{
			entry.round18FogMode = ((!(actor.Round18DefaultVisibility() is HiddenUnderShroud hiddenUnderShroud)) ? Round18RadarVisibility.NativeQuery : hiddenUnderShroud.Round18RadarCenterVisibility());
		}
		if (entry.round18FogMode != Round18RadarVisibility.Explored && (entry.round18FogMode != Round18RadarVisibility.ExploredWithoutFog || fogEnabled))
		{
			return !world.FogObscures(actor);
		}
		return true;
	}
}
