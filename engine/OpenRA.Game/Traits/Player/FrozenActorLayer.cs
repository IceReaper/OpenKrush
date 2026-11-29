#region Copyright & License Information
/*
 * Copyright 2007-2021 The OpenRA Developers (see AUTHORS)
 * This file is part of OpenRA, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */
#endregion

using System;
using System.Collections.Generic;
using System.Linq;
using OpenRA.Graphics;
using OpenRA.Primitives;
using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;

namespace OpenRA.Traits
{
	public interface ICreatesFrozenActors
	{
		void OnVisibilityChanged(FrozenActor frozen);
	}

	[TraitLocation(SystemActors.Player)]
	[Desc("Required for FrozenUnderFog to work. Attach this to the player actor.")]
	public class FrozenActorLayerInfo : TraitInfo, Requires<ShroudInfo>
	{
		[Desc("Size of partition bins (cells)")]
		public readonly int BinSize = 10;

		public override object Create(ActorInitializer init) { return new FrozenActorLayer(init.Self, this); }
	}

	public class FrozenActor
	{
		public readonly PPos[] Footprint;
		public readonly WPos CenterPosition;
		readonly Actor actor;
		readonly ICreatesFrozenActors frozenTrait;
		readonly Player viewer;
		readonly Shroud shroud;
		readonly List<WPos> targetablePositions = new List<WPos>();

		public Player Owner { get; private set; }
		public BitSet<TargetableType> TargetTypes { get; private set; }
		public IEnumerable<WPos> TargetablePositions
		{
			get
			{
				IEnumerable<WPos> enumerable = round9SharedPositions;
				return enumerable ?? targetablePositions;
			}
		}

		public ITooltipInfo TooltipInfo { get; private set; }
		public Player TooltipOwner { get; private set; }
		readonly ITooltip[] tooltips;

		public int HP { get; private set; }
		public DamageState DamageState { get; private set; }
		readonly IHealth health;

		// The Visible flag is tied directly to the actor visibility under the fog.
		// If Visible is true, the actor is made invisible (via FrozenUnderFog/IDefaultVisibility)
		// and this FrozenActor is rendered instead.
		// The Hidden flag covers the edge case that occurs when the backing actor was last "seen"
		// to be cloaked or otherwise not CanBeViewedByPlayer()ed. Setting Visible to true when
		// the actor is hidden under the fog would leak the actors position via the tooltips and
		// AutoTargetability, and keeping Visible as false would cause the actor to be rendered
		// under the fog.
		public bool Visible = true;
		public bool Hidden = false;

		public bool Shrouded { get; private set; }
		bool needRenderables;
		public bool NeedRenderables
		{
			get => needRenderables;
			set
			{
				if (needRenderables == value)
					return;

				needRenderables = value;
				round19RenderObserver?.Round19NeedRenderablesChanged(value);
			}
		}
		public IRenderable[] Renderables = NoRenderables;
		public Rectangle[] ScreenBounds = NoBounds;

		public Polygon MouseBounds = Polygon.Empty;

		static readonly IRenderable[] NoRenderables = Array.Empty<IRenderable>();
		static readonly Rectangle[] NoBounds = Array.Empty<Rectangle>();

		int flashTicks;
		TintModifiers flashModifiers;
		float3 flashTint;
		float? flashAlpha;

		public FrozenActor(Actor actor, ICreatesFrozenActors frozenTrait, PPos[] footprint, Player viewer, bool startsRevealed)
		{
			this.actor = actor;
			this.frozenTrait = frozenTrait;
			this.viewer = viewer;
			shroud = viewer.Shroud;
			NeedRenderables = startsRevealed;

			// Consider all cells inside the map area (ignoring the current map bounds)
			Footprint = footprint
				.Where(m => shroud.Contains(m))
				.ToArray();

			if (Footprint.Length == 0)
				throw new ArgumentException(("This frozen actor has no footprint.\n" +
					"Actor Name: {0}\n" +
					"Actor Location: {1}\n" +
					"Input footprint: [{2}]\n" +
					"Input footprint (after shroud.Contains): [{3}]")
					.F(actor.Info.Name,
					actor.Location.ToString(),
					footprint.Select(p => p.ToString()).JoinWith("|"),
					footprint.Select(p => shroud.Contains(p).ToString()).JoinWith("|")));

			CenterPosition = actor.CenterPosition;

			tooltips = actor.TraitsImplementing<ITooltip>().ToArray();
			health = actor.TraitOrDefault<IHealth>();

			UpdateVisibility();
		}

		public uint ID => actor.ActorID;
		public bool IsValid => Owner != null;
		public ActorInfo Info => actor.Info;
		public Actor Actor => !actor.IsDead ? actor : null;
		public Player Viewer => viewer;

		public void RefreshState()
		{
			round12LastSnapshot = null;
			round9SharedPositions = null;
			round9HasTooltip = false;
			Owner = actor.Owner;
			TargetTypes = actor.GetEnabledTargetTypes();
			targetablePositions.Clear();
			Actor.AppendTargetablePositions(targetablePositions, actor);
			Hidden = !actor.CanBeViewedByPlayer(viewer);
			if (health != null)
			{
				HP = health.HP;
				DamageState = health.DamageState;
			}

			ITooltip tooltip = tooltips.FirstEnabledTraitOrDefault();
			if (tooltip != null)
			{
				TooltipInfo = tooltip.TooltipInfo;
				TooltipOwner = tooltip.Owner;
				round9HasTooltip = true;
			}
		}

		public void Tick()
		{
			if (flashTicks > 0)
				flashTicks--;
		}

		public void UpdateVisibility()
		{
			var wasVisible = Visible;
			Shrouded = true;
			Visible = true;

			// PERF: Avoid LINQ.
			foreach (var puv in Footprint)
			{
				if (shroud.IsVisible(puv))
				{
					Visible = false;
					Shrouded = false;
					break;
				}

				if (Shrouded && shroud.IsExplored(puv))
					Shrouded = false;
			}

			// Force the backing trait to update so other actors can't
			// query inconsistent state (both hidden or both visible)
			if (Visible != wasVisible)
				frozenTrait.OnVisibilityChanged(this);

			NeedRenderables |= Visible && !wasVisible;
		}

		public void Invalidate()
		{
			Owner = null;
		}

		public void Flash(Color color, float alpha)
		{
			flashTicks = 5;
			flashModifiers = TintModifiers.ReplaceColor;
			flashTint = new float3(color.R, color.G, color.B) / 255f;
			flashAlpha = alpha;
		}

		public void Flash(float3 tint)
		{
			flashTicks = 5;
			flashModifiers = TintModifiers.None;
			flashTint = tint;
			flashAlpha = null;
		}

		public IEnumerable<IRenderable> Render(WorldRenderer wr)
		{
			if (Shrouded)
				return NoRenderables;

			if (flashTicks > 0 && flashTicks % 2 == 0)
			{
				return Renderables.Concat(Renderables.Where(r => !r.IsDecoration && r is IModifyableRenderable)
					.Select(r =>
					{
						var mr = (IModifyableRenderable)r;
						mr = mr.WithTint(flashTint, mr.TintModifiers | flashModifiers);
						if (flashAlpha.HasValue)
							mr = mr.WithAlpha(flashAlpha.Value);

						return mr;
					}));
			}

			return Renderables;
		}

		public bool HasRenderables => !Shrouded && Renderables.Any();

		public override string ToString()
		{
			return $"{Info.Name} {ID}{(IsValid ? "" : " (invalid)")}";
		}

		private ReadOnlyCollection<WPos> round9SharedPositions;

		private bool round9HasTooltip;

		private FrozenBuildingSnapshot round12LastSnapshot;

		private PPos[] round17ExploredFootprint;

		private long round17ExploredRevision;

		private bool round17ExploredDisabled;

		private bool round17Explored;

		private IRound19FrozenRenderObserver round19RenderObserver;

		public void RefreshTargetStateFrom(FrozenActor source)
		{
			round12LastSnapshot = null;
			round9SharedPositions = null;
			round9HasTooltip = false;
			if (source == null || source == this || source.actor != actor)
			{
				RefreshState();
				return;
			}

			Owner = actor.Owner;
			TargetTypes = source.TargetTypes;
			targetablePositions.Clear();
			targetablePositions.AddRange(source.TargetablePositions);
			Hidden = !actor.CanBeViewedByPlayer(viewer);
			if (health != null)
			{
				HP = health.HP;
				DamageState = health.DamageState;
			}

			ITooltip tooltip = tooltips.FirstEnabledTraitOrDefault();
			if (tooltip != null)
			{
				TooltipInfo = tooltip.TooltipInfo;
				TooltipOwner = tooltip.Owner;
				round9HasTooltip = true;
			}
		}

		public void RefreshStateForSharing()
		{
			ReadOnlyCollection<WPos> readOnlyCollection = round9SharedPositions;
			RefreshState();
			bool flag = readOnlyCollection != null && readOnlyCollection.Count == targetablePositions.Count;
			int num = 0;
			while (flag && num < targetablePositions.Count)
			{
				flag = readOnlyCollection[num] == targetablePositions[num];
				num++;
			}

			round9SharedPositions = (flag ? readOnlyCollection : Array.AsReadOnly(targetablePositions.ToArray()));
		}

		public void RefreshStateFromShared(FrozenActor source)
		{
			round12LastSnapshot = null;
			if (source == null || source.actor != actor || source.round9SharedPositions == null)
			{
				RefreshState();
				return;
			}

			Owner = source.Owner;
			TargetTypes = source.TargetTypes;
			round9SharedPositions = source.round9SharedPositions;
			Hidden = !actor.CanBeViewedByPlayer(viewer);
			if (health != null)
			{
				HP = source.HP;
				DamageState = source.DamageState;
			}

			round9HasTooltip = source.round9HasTooltip;
			if (round9HasTooltip)
			{
				TooltipInfo = source.TooltipInfo;
				TooltipOwner = source.TooltipOwner;
			}
		}

		public FrozenBuildingSnapshot Round12PublishSnapshot(FrozenBuildingSnapshot last)
		{
			RefreshStateForSharing();
			if (last == null || !last.Matches(this, round9SharedPositions, round9HasTooltip))
			{
				last = new FrozenBuildingSnapshot(this, round9SharedPositions, round9HasTooltip);
			}

			round9SharedPositions = last.Positions;
			round12LastSnapshot = last;
			return last;
		}

		public void Round12ApplySnapshot(FrozenBuildingSnapshot shared)
		{
			Round17ApplySnapshotData(shared);
			Hidden = !actor.CanBeViewedByPlayer(viewer);
		}

		public FrozenBuildingSnapshot Round15PublishWithStablePositions(FrozenBuildingSnapshot last)
		{
			Owner = actor.Owner;
			TargetTypes = actor.GetEnabledTargetTypes();
			round9SharedPositions = last.Positions;
			Hidden = !actor.CanBeViewedByPlayer(viewer);
			if (health != null)
			{
				HP = health.HP;
				DamageState = health.DamageState;
			}

			ITooltip tooltip = tooltips.FirstEnabledTraitOrDefault();
			round9HasTooltip = tooltip != null;
			if (round9HasTooltip)
			{
				TooltipInfo = tooltip.TooltipInfo;
				TooltipOwner = tooltip.Owner;
			}

			if (!last.Matches(this, round9SharedPositions, round9HasTooltip))
			{
				last = new FrozenBuildingSnapshot(this, round9SharedPositions, round9HasTooltip);
			}

			round12LastSnapshot = last;
			return last;
		}

		public bool Round17AnyExplored(PPos[] footprint)
		{
			long num = shroud.Round17GetExplorationRevision();
			bool disabled = shroud.Disabled;
			if (round17ExploredFootprint == footprint && round17ExploredRevision == num && round17ExploredDisabled == disabled)
			{
				return round17Explored;
			}

			bool flag = false;
			foreach (PPos puv in footprint)
			{
				if (shroud.IsExplored(puv))
				{
					flag = true;
					break;
				}
			}

			round17ExploredFootprint = footprint;
			round17ExploredRevision = num;
			round17ExploredDisabled = disabled;
			return round17Explored = flag;
		}

		public void Round17ApplySnapshotWithVisibility(FrozenBuildingSnapshot shared, bool hidden)
		{
			Round17ApplySnapshotData(shared);
			Hidden = hidden;
		}

		private void Round17ApplySnapshotData(FrozenBuildingSnapshot shared)
		{
			if (round12LastSnapshot != shared)
			{
				Owner = shared.Owner;
				TargetTypes = shared.TargetTypes;
				round9SharedPositions = shared.Positions;
				if (health != null)
				{
					HP = shared.HP;
					DamageState = shared.DamageState;
				}

				round9HasTooltip = shared.HasTooltip;
				if (round9HasTooltip)
				{
					TooltipInfo = shared.TooltipInfo;
					TooltipOwner = shared.TooltipOwner;
				}

				round12LastSnapshot = shared;
			}
		}

		internal ReadOnlyCollection<WPos> Round18ReadSharedPositions()
		{
			return round9SharedPositions;
		}

		public bool Round19WatchRenderRequests(IRound19FrozenRenderObserver observer)
		{
			round19RenderObserver = observer;
			return NeedRenderables;
		}
	}

	public class FrozenActorLayer : IRender, ITick, ISync
	{
		[Sync]
		public int VisibilityHash;

		[Sync]
		public int FrozenHash;

		readonly int binSize;
		readonly World world;
		readonly Player owner;
		readonly Dictionary<uint, FrozenActor> frozenActorsById;
		readonly SpatiallyPartitioned<uint> partitionedFrozenActorIds;
		readonly HashSet<uint> dirtyFrozenActorIds = new HashSet<uint>();

		public FrozenActorLayer(Actor self, FrozenActorLayerInfo info)
		{
			binSize = info.BinSize;
			world = self.World;
			owner = self.Owner;
			frozenActorsById = new Dictionary<uint, FrozenActor>();
			partitionedFrozenActorIds = new SpatiallyPartitioned<uint>(world.Map.MapSize.X, world.Map.MapSize.Y, binSize);
			self.Trait<Shroud>().OnShroudChanged += (PPos uv) =>
			{
				partitionedFrozenActorIds.Round13AppendAt(new int2(uv.U, uv.V), dirtyFrozenActorIds);
			};
		}

		public void Add(FrozenActor fa)
		{
			frozenActorsById.Add(fa.ID, fa);
			world.ScreenMap.AddOrUpdate(owner, fa);
			partitionedFrozenActorIds.Add(fa.ID, FootprintBounds(fa));
		}

		public void Remove(FrozenActor fa)
		{
			partitionedFrozenActorIds.Remove(fa.ID);
			world.ScreenMap.Remove(owner, fa);
			frozenActorsById.Remove(fa.ID);
		}

		Rectangle FootprintBounds(FrozenActor fa)
		{
			var p1 = fa.Footprint[0];
			var minU = p1.U;
			var maxU = p1.U;
			var minV = p1.V;
			var maxV = p1.V;
			foreach (var p in fa.Footprint)
			{
				if (minU > p.U)
					minU = p.U;
				else if (maxU < p.U)
					maxU = p.U;

				if (minV > p.V)
					minV = p.V;
				else if (maxV < p.V)
					maxV = p.V;
			}

			return Rectangle.FromLTRB(minU, minV, maxU + 1, maxV + 1);
		}

		void ITick.Tick(Actor self)
		{
			var frozenActorsToRemove = new List<FrozenActor>();
			VisibilityHash = 0;
			FrozenHash = 0;

			foreach (var kvp in frozenActorsById)
			{
				var id = kvp.Key;
				var hash = (int)id;
				FrozenHash += hash;

				var frozenActor = kvp.Value;
				frozenActor.Tick();
				if (dirtyFrozenActorIds.Contains(id))
					frozenActor.UpdateVisibility();

				if (frozenActor.Visible)
					VisibilityHash += hash;
				else if (frozenActor.Actor == null)
					frozenActorsToRemove.Add(frozenActor);
			}

			dirtyFrozenActorIds.Clear();

			foreach (var fa in frozenActorsToRemove)
				Remove(fa);
		}

		public virtual IEnumerable<IRenderable> Render(Actor self, WorldRenderer wr)
		{
			return world.ScreenMap.RenderableFrozenActorsInBox(owner, wr.Viewport.TopLeft, wr.Viewport.BottomRight)
				.Where(f => f.Visible)
				.SelectMany(ff => ff.Render(wr));
		}

		public IEnumerable<Rectangle> ScreenBounds(Actor self, WorldRenderer wr)
		{
			// Player-actor render traits don't require screen bounds
			yield break;
		}

		public FrozenActor FromID(uint id)
		{
			if (!frozenActorsById.TryGetValue(id, out var fa))
				return null;

			return fa;
		}

		public IEnumerable<FrozenActor> FrozenActorsInRegion(CellRegion region, bool onlyVisible = true)
		{
			var tl = region.TopLeft;
			var br = region.BottomRight;
			return partitionedFrozenActorIds.InBox(Rectangle.FromLTRB(tl.X, tl.Y, br.X, br.Y))
				.Select(FromID)
				.Where(fa => fa.IsValid && (!onlyVisible || fa.Visible));
		}

		public IEnumerable<FrozenActor> FrozenActorsInCircle(World world, WPos origin, WDist r, bool onlyVisible = true)
		{
			var centerCell = world.Map.CellContaining(origin);
			var cellRange = (r.Length + 1023) / 1024;
			var tl = centerCell - new CVec(cellRange, cellRange);
			var br = centerCell + new CVec(cellRange, cellRange);

			// Target ranges are calculated in 2D, so ignore height differences
			return partitionedFrozenActorIds.InBox(Rectangle.FromLTRB(tl.X, tl.Y, br.X, br.Y))
				.Select(FromID)
				.Where(fa => fa.IsValid &&
					(!onlyVisible || fa.Visible) &&
					(fa.CenterPosition - origin).HorizontalLengthSquared <= r.LengthSquared);
		}

		private Stack<Round16FrozenQuery> round16Queries;

		public Round16FrozenQuery Round16RentCircle(World world, WPos origin, WDist radius)
		{
			CPos cPos = world.Map.CellContaining(origin);
			int num = (radius.Length + 1023) / 1024;
			if (!(round16Queries ?? (round16Queries = new Stack<Round16FrozenQuery>())).TryPop(out var result))
			{
				result = new Round16FrozenQuery();
			}

			result.Layer = this;
			try
			{
				Rectangle box = Rectangle.FromLTRB(cPos.X - num, cPos.Y - num, cPos.X + num, cPos.Y + num);
				partitionedFrozenActorIds.Round16AppendOrdered(box, result.Ids, result.Seen);
				return result;
			}
			catch
			{
				result.Dispose();
				throw;
			}
		}

		internal void Round16ReturnQuery(Round16FrozenQuery query)
		{
			round16Queries.Push(query);
		}
	}
}
