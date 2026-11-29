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

using System.Collections.Generic;
using System.Linq;
using OpenRA.Graphics;
using OpenRA.Primitives;
using OpenRA.Traits;
using System.Runtime.CompilerServices;
using OpenRA.Mods.Common.Round3Performance;

namespace OpenRA.Mods.Common.Traits
{
	[Desc("This actor will remain visible (but not updated visually) under fog, once discovered.")]
	public class FrozenUnderFogInfo : TraitInfo, Requires<BuildingInfo>, IDefaultVisibilityInfo
	{
		[Desc("Players with these relationships can always see the actor.")]
		public readonly PlayerRelationship AlwaysVisibleRelationships = PlayerRelationship.Ally;

		public override object Create(ActorInitializer init) { return new FrozenUnderFog(init, this); }
	}

	public class FrozenUnderFog : ICreatesFrozenActors, IRenderModifier, IDefaultVisibility, ITick, ITickRender, ISync, INotifyCreated, INotifyOwnerChanged, INotifyActorDisposing, IUnmodifiedScreenBounds, IRenderVisibilityFilter, IRound19FrozenRenderObserver
	{
		[Sync]
		public int VisibilityHash;

		readonly FrozenUnderFogInfo info;
		readonly bool startsRevealed;
		readonly PPos[] footprint;

		PlayerDictionary<FrozenState> frozenStates;
		bool isRendering;
		bool created;

		class FrozenState
		{
			public readonly FrozenActor FrozenActor;
			public bool IsVisible;
			public FrozenState(FrozenActor frozenActor)
			{
				FrozenActor = frozenActor;
			}
		}

		public FrozenUnderFog(ActorInitializer init, FrozenUnderFogInfo info)
		{
			this.info = info;

			var map = init.World.Map;

			// Explore map-placed actors if the "Explore Map" option is enabled
			var shroudInfo = init.World.Map.Rules.Actors[SystemActors.Player].TraitInfo<ShroudInfo>();
			var exploredMap = init.World.LobbyInfo.GlobalSettings.OptionOrDefault("explored", shroudInfo.ExploredMapCheckboxEnabled);
			startsRevealed = exploredMap && init.Contains<SpawnedByMapInit>() && !init.Contains<HiddenUnderFogInit>();
			var buildingInfo = init.Self.Info.TraitInfoOrDefault<BuildingInfo>();
			var footprintCells = buildingInfo?.FrozenUnderFogTiles(init.Self.Location).ToList() ?? new List<CPos>() { init.Self.Location };
			footprint = footprintCells.SelectMany(c => map.ProjectedCellsCovering(c.ToMPos(map))).ToArray();
		}

		void INotifyCreated.Created(Actor self)
		{
			frozenStates = new PlayerDictionary<FrozenState>(self.World, (player, playerIndex) =>
			{
				var frozenActor = new FrozenActor(self, this, footprint, player, startsRevealed);
				player.PlayerActor.Trait<FrozenActorLayer>().Add(frozenActor);
				return new FrozenState(frozenActor) { IsVisible = startsRevealed };
			});
		}

		void UpdateFrozenActor(Actor self, FrozenActor frozenActor, int playerIndex)
		{
			VisibilityHash |= 1 << (playerIndex % 32);
			frozenActor.RefreshState();
		}

		void ICreatesFrozenActors.OnVisibilityChanged(FrozenActor frozen)
		{
			// Ignore callbacks during initial setup
			if (!created)
				return;

			// Update state visibility to match the frozen actor to ensure consistency within the tick
			// The rest of the state will be updated by ITick.Tick below
			frozenStates[frozen.Viewer].IsVisible = !frozen.Visible;
		}

		bool IsVisibleInner(Actor self, Player byPlayer)
		{
			// If fog is disabled visibility is determined by shroud
			if (!byPlayer.Shroud.FogEnabled)
				return byPlayer.Shroud.AnyExplored(footprint);

			return frozenStates[byPlayer].IsVisible;
		}

		public bool IsVisible(Actor self, Player byPlayer)
		{
			if (byPlayer == null)
				return true;

			var relationship = self.Owner.RelationshipWith(byPlayer);
			return info.AlwaysVisibleRelationships.HasRelationship(relationship) || IsVisibleInner(self, byPlayer);
		}

		void ITick.Tick(Actor self)
		{
			if (self.Disposed)
				return;
			FrozenActor source = null;
			var count = frozenStates.Count;
			if (!created && startsRevealed)
			{
				var shareAtStart = Round19CanShare(self);
				for (var i = 0; i < count; i++)
					RefreshBatch(frozenStates[i].FrozenActor, i, shareAtStart, ref source);
				created = true;
				return;
			}

			VisibilityHash = 0;
			var share = false;
			var hasVisibleViewer = false;
			for (var i = 0; i < count; i++)
			{
				var state = frozenStates[i];
				var frozen = state.FrozenActor;
				state.IsVisible = !frozen.Visible;
				if (!state.IsVisible)
					continue;
				if (!hasVisibleViewer)
				{
					hasVisibleViewer = true;
					share = Round19CanShare(self);
				}

				RefreshBatch(frozen, i, share, ref source);
			}
		}

		void ITickRender.TickRender(WorldRenderer renderer, Actor self)
		{
			if (!round19RenderCountInitialized)
			{
				for (var i = 0; i < frozenStates.Count; i++)
					if (frozenStates[i].FrozenActor.Round19WatchRenderRequests(this))
						round19PendingRenderCount++;
				round19RenderCountInitialized = true;
			}

			if (round19PendingRenderCount == 0)
				return;
			IRenderable[] renderables = null;
			Rectangle[] screenBounds = null;
			var mouseBounds = Polygon.Empty;
			for (var i = 0; i < frozenStates.Count; i++)
			{
				var frozen = frozenStates[i].FrozenActor;
				if (!frozen.NeedRenderables)
					continue;
				if (renderables == null)
				{
					isRendering = true;
					renderables = self.Render(renderer).ToArray();
					screenBounds = self.ScreenBounds(renderer).ToArray();
					mouseBounds = self.MouseBounds(renderer);
					isRendering = false;
				}

				frozen.NeedRenderables = false;
				frozen.Renderables = renderables;
				frozen.ScreenBounds = screenBounds;
				frozen.MouseBounds = mouseBounds;
				self.World.ScreenMap.AddOrUpdate(self.World.Players[i], frozen);
			}
		}

		IEnumerable<IRenderable> IRenderModifier.ModifyRender(Actor self, WorldRenderer wr, IEnumerable<IRenderable> r)
		{
			return IsVisible(self, self.World.RenderPlayer) || isRendering ? r : SpriteRenderable.None;
		}

		IEnumerable<Rectangle> IRenderModifier.ModifyScreenBounds(Actor self, WorldRenderer wr, IEnumerable<Rectangle> bounds)
		{
			return bounds;
		}

		void INotifyOwnerChanged.OnOwnerChanged(Actor self, Player oldOwner, Player newOwner)
		{
			// Force a state update for the old owner so the tooltip etc doesn't show them as the owner
			var oldOwnerIndex = self.World.Players.IndexOf(oldOwner);
			UpdateFrozenActor(self, frozenStates[oldOwnerIndex].FrozenActor, oldOwnerIndex);
		}

		void INotifyActorDisposing.Disposing(Actor self)
		{
			// Invalidate the frozen actor (which exists if this actor was captured from an enemy)
			// for the current owner
			frozenStates[self.Owner].FrozenActor.Invalidate();
		}

		private FrozenBuildingSnapshot round12Snapshot;

		private Round15FrozenGeometry round15Geometry;

		private bool round17DirectVisibility;

		private bool round19RenderCountInitialized;

		private int round19PendingRenderCount;

		private bool round19SharingInitialized;

		private int round19SharingVersion;

		private bool round19Share;

		private void RefreshBatch(FrozenActor frozen, int index, bool share, ref FrozenActor source)
		{
			VisibilityHash |= 1 << index % 32;
			if (!share)
			{
				round15Geometry?.Invalidate();
				frozen.RefreshState();
				return;
			}

			if (source == null)
			{
				Actor actor = frozen.Actor;
				round17DirectVisibility = actor != null && GetType() == typeof(FrozenUnderFog) && actor.Round17HasOnlyVisibilityProvider(this);
				bool flag = (round15Geometry ?? (round15Geometry = new Round15FrozenGeometry())).IsUnchanged(actor);
				round12Snapshot = ((flag && round12Snapshot != null) ? frozen.Round15PublishWithStablePositions(round12Snapshot) : frozen.Round12PublishSnapshot(round12Snapshot));
				source = frozen;
				return;
			}

			if (!round17DirectVisibility)
			{
				frozen.Round12ApplySnapshot(round12Snapshot);
				return;
			}

			Player viewer = frozen.Viewer;
			bool flag2 = (viewer.Shroud.FogEnabled ? frozenStates[index].IsVisible : frozen.Round17AnyExplored(footprint));
			if (!flag2)
			{
				flag2 = info.AlwaysVisibleRelationships.HasRelationship(source.Owner.RelationshipWith(viewer));
			}

			frozen.Round17ApplySnapshotWithVisibility(round12Snapshot, !flag2);
		}

		public bool ScreenBoundsUnmodified
		{
			get
			{
				return GetType() == typeof(FrozenUnderFog);
			}
		}

		public bool IsVisibilityFilterOnly
		{
			get
			{
				return GetType() == typeof(FrozenUnderFog);
			}
		}

		bool Round19CanShare(Actor self)
		{
			var version = self.TraitQueryVersion;
			if (!round19SharingInitialized || round19SharingVersion != version)
			{
				round19Share = FrozenSharing.CanShare(self);
				round19SharingVersion = version;
				round19SharingInitialized = true;
			}

			return round19Share;
		}

		void IRound19FrozenRenderObserver.Round19NeedRenderablesChanged(bool pending)
		{
			if (round19RenderCountInitialized)
				round19PendingRenderCount += pending ? 1 : -1;
		}
	}

	public class HiddenUnderFogInit : RuntimeFlagInit, ISingleInstanceInit { }
}
