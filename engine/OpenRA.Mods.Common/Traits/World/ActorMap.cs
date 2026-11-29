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
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Mods.Common.Performance;
using OpenRA.Mods.Common.Round3Performance;

namespace OpenRA.Mods.Common.Traits
{
	[TraitLocation(SystemActors.World | SystemActors.EditorWorld)]
	public class ActorMapInfo : TraitInfo
	{
		[Desc("Size of partition bins (cells)")]
		public readonly int BinSize = 10;

		public override object Create(ActorInitializer init) { return new ActorMap(init.World, this); }
	}

	public class ActorMap : IActorMap, ITick, INotifyCreated
	{
		class InfluenceNode
		{
			public InfluenceNode Next;
			public SubCell SubCell;
			public Actor Actor;
		}

		class Bin
		{
			public readonly List<Actor> Actors = new List<Actor>();
			public readonly List<ProximityTrigger> ProximityTriggers = new List<ProximityTrigger>();

			public List<Actor> round11ProjectileBlockers;
		}

		class CellTrigger
		{
			public readonly CPos[] Footprint;
			public bool Dirty;

			readonly Action<Actor> onActorEntered;
			readonly Action<Actor> onActorExited;
			readonly HashSet<Actor> oldActors = new HashSet<Actor>();
			readonly HashSet<Actor> currentActors = new HashSet<Actor>();

			public CellTrigger(CPos[] footprint, Action<Actor> onActorEntered, Action<Actor> onActorExited)
			{
				Footprint = footprint;

				this.onActorEntered = onActorEntered;
				this.onActorExited = onActorExited;

				// Notify any actors that are initially inside the trigger zone
				Dirty = true;
			}

			public void Tick(ActorMap actorMap)
			{
				if (!Dirty)
					return;

				// PERF: Reuse collection to avoid allocations.
				oldActors.Clear();
				oldActors.UnionWith(currentActors);

				currentActors.Clear();
				currentActors.UnionWith(Footprint.SelectMany(actorMap.GetActorsAt));

				if (onActorEntered != null)
					foreach (var a in currentActors)
						if (!oldActors.Contains(a))
							onActorEntered(a);

				if (onActorExited != null)
					foreach (var a in oldActors)
						if (!currentActors.Contains(a))
							onActorExited(a);

				Dirty = false;
			}
		}

		class ProximityTrigger : IDisposable
		{
			public WPos TopLeft { get; private set; }
			public WPos BottomRight { get; private set; }

			public bool Dirty;

			readonly Action<Actor> onActorEntered;
			readonly Action<Actor> onActorExited;
			readonly HashSet<Actor> oldActors = new HashSet<Actor>();
			readonly HashSet<Actor> currentActors = new HashSet<Actor>();

			WPos position;
			WDist range;
			WDist vRange;

			public ProximityTrigger(WPos pos, WDist range, WDist vRange, Action<Actor> onActorEntered, Action<Actor> onActorExited)
			{
				this.onActorEntered = onActorEntered;
				this.onActorExited = onActorExited;

				Update(pos, range, vRange);
			}

			public void Update(WPos newPos, WDist newRange, WDist newVRange)
			{
				position = newPos;
				range = newRange;
				vRange = newVRange;

				var offset = new WVec(newRange, newRange, newVRange);

				TopLeft = newPos - offset;
				BottomRight = newPos + offset;

				Dirty = true;
			}

			public void Tick(ActorMap am)
			{
				if (!Dirty)
					return;

				// PERF: Reuse collection to avoid allocations.
				oldActors.Clear();
				oldActors.UnionWith(currentActors);

				var delta = new WVec(range, range, WDist.Zero);
				currentActors.Clear();
				currentActors.UnionWith(
					am.ActorsInBox(position - delta, position + delta)
					.Where(a => (a.CenterPosition - position).HorizontalLengthSquared < range.LengthSquared
						&& (vRange.Length == 0 || (a.World.Map.DistanceAboveTerrain(a.CenterPosition).LengthSquared <= vRange.LengthSquared))));

				if (onActorEntered != null)
					foreach (var a in currentActors)
						if (!oldActors.Contains(a))
							onActorEntered(a);

				if (onActorExited != null)
					foreach (var a in oldActors)
						if (!currentActors.Contains(a))
							onActorExited(a);

				Dirty = false;
			}

			public void Dispose()
			{
				if (onActorExited != null)
					foreach (var a in currentActors)
						onActorExited(a);
			}
		}

		readonly ActorMapInfo info;
		readonly Map map;
		readonly Dictionary<int, CellTrigger> cellTriggers = new Dictionary<int, CellTrigger>();
		readonly Dictionary<CPos, List<CellTrigger>> cellTriggerInfluence = new Dictionary<CPos, List<CellTrigger>>();
		readonly Dictionary<int, ProximityTrigger> proximityTriggers = new Dictionary<int, ProximityTrigger>();
		int nextTriggerId;

		CellLayer<InfluenceNode>[] influence;

		// Index 0 is kept null as layer 0 is used for the ground layer.
		public ICustomMovementLayer[] CustomMovementLayers = new ICustomMovementLayer[] { null };
		public event Action<CPos> CellUpdated;
		readonly Bin[] bins;
		readonly int rows, cols;

		// Position updates are done in one pass
		// to ensure consistency during a tick
		readonly HashSet<Actor> addActorPosition = new HashSet<Actor>();
		readonly HashSet<Actor> removeActorPosition = new HashSet<Actor>();
		readonly Predicate<Actor> actorShouldBeRemoved;

		public WDist LargestActorRadius { get; private set; }
		public WDist LargestBlockingActorRadius { get; private set; }

		public ActorMap(World world, ActorMapInfo info)
		{
			this.info = info;
			map = world.Map;
			influence = new[] { new CellLayer<InfluenceNode>(world.Map) };

			cols = CellCoordToBinIndex(world.Map.MapSize.X) + 1;
			rows = CellCoordToBinIndex(world.Map.MapSize.Y) + 1;
			bins = new Bin[rows * cols];
			for (var row = 0; row < rows; row++)
				for (var col = 0; col < cols; col++)
					bins[row * cols + col] = new Bin();

			// PERF: Cache this delegate so it does not have to be allocated repeatedly.
			actorShouldBeRemoved = removeActorPosition.Contains;

			LargestActorRadius = map.Rules.Actors.SelectMany(a => a.Value.TraitInfos<HitShapeInfo>()).Max(h => h.Type.OuterRadius);
			var blockers = map.Rules.Actors.Where(a => a.Value.HasTraitInfo<IBlocksProjectilesInfo>());
			LargestBlockingActorRadius = blockers.Any() ? blockers.SelectMany(a => a.Value.TraitInfos<HitShapeInfo>()).Max(h => h.Type.OuterRadius) : WDist.Zero;
		}

		void INotifyCreated.Created(Actor self)
		{
			var customMovementLayers = self.TraitsImplementing<ICustomMovementLayer>().ToList();
			if (customMovementLayers.Count == 0)
				return;

			var length = customMovementLayers.Max(cml => cml.Index) + 1;
			Array.Resize(ref CustomMovementLayers, length);
			Array.Resize(ref influence, length);

			foreach (var cml in customMovementLayers)
			{
				CustomMovementLayers[cml.Index] = cml;
				influence[cml.Index] = new CellLayer<InfluenceNode>(self.World.Map);
			}
		}

		struct ActorsAtEnumerator : IEnumerator<Actor>
		{
			InfluenceNode node;
			Actor current;

			public ActorsAtEnumerator(InfluenceNode node)
			{
				this.node = node;
				current = null;
			}

			public void Reset() { throw new NotSupportedException(); }
			public Actor Current => current;

			object IEnumerator.Current => current;
			public void Dispose() { }
			public bool MoveNext()
			{
				while (node != null)
				{
					current = node.Actor;
					node = node.Next;
					if (!current.Disposed)
						return true;
				}

				return false;
			}
		}

		readonly struct ActorsAtEnumerable : IEnumerable<Actor>
		{
			readonly InfluenceNode node;
			public ActorsAtEnumerable(InfluenceNode node) { this.node = node; }
			public IEnumerator<Actor> GetEnumerator() { return new ActorsAtEnumerator(node); }
			IEnumerator IEnumerable.GetEnumerator() { return GetEnumerator(); }
		}

		public IEnumerable<Actor> GetActorsAt(CPos a)
		{
			// PERF: Custom enumerator for efficiency - using `yield` is slower.
			var uv = a.ToMPos(map);
			var layer = influence[a.Layer];
			if (!layer.Contains(uv))
				return Enumerable.Empty<Actor>();

			return new ActorsAtEnumerable(layer[uv]);
		}

		public IEnumerable<Actor> GetActorsAt(CPos a, SubCell sub)
		{
			var uv = a.ToMPos(map);
			var layer = influence[a.Layer];
			if (!layer.Contains(uv))
				yield break;

			var always = sub == SubCell.FullCell || sub == SubCell.Any;
			for (var i = layer[uv]; i != null; i = i.Next)
				if (!i.Actor.Disposed && (i.SubCell == sub || i.SubCell == SubCell.FullCell || always))
					yield return i.Actor;
		}

		public bool HasFreeSubCell(CPos cell, bool checkTransient = true)
		{
			return FreeSubCell(cell, SubCell.Any, checkTransient) != SubCell.Invalid;
		}

		public SubCell FreeSubCell(CPos cell, SubCell preferredSubCell = SubCell.Any, bool checkTransient = true)
		{
			var uv = cell.ToMPos(map);
			var layer = influence[cell.Layer];
			if (!layer.Contains(uv))
				return preferredSubCell != SubCell.Any ? preferredSubCell : SubCell.First;

			if (preferredSubCell != SubCell.Any && !AnyActorsAt(uv, cell, layer, preferredSubCell, checkTransient))
				return preferredSubCell;

			if (!AnyActorsAt(uv, layer))
				return map.Grid.DefaultSubCell;

			for (var i = (int)SubCell.First; i < map.Grid.SubCellOffsets.Length; i++)
				if (i != (int)preferredSubCell && !AnyActorsAt(uv, cell, layer, (SubCell)i, checkTransient))
					return (SubCell)i;

			return SubCell.Invalid;
		}

		public SubCell FreeSubCell(CPos cell, SubCell preferredSubCell, Func<Actor, bool> checkIfBlocker)
		{
			var uv = cell.ToMPos(map);
			var layer = influence[cell.Layer];
			if (!layer.Contains(uv))
				return preferredSubCell != SubCell.Any ? preferredSubCell : SubCell.First;

			if (preferredSubCell != SubCell.Any && !AnyActorsAt(uv, layer, preferredSubCell, checkIfBlocker))
				return preferredSubCell;

			if (!AnyActorsAt(uv, layer))
				return map.Grid.DefaultSubCell;

			for (var i = (byte)SubCell.First; i < map.Grid.SubCellOffsets.Length; i++)
				if (i != (byte)preferredSubCell && !AnyActorsAt(uv, layer, (SubCell)i, checkIfBlocker))
					return (SubCell)i;

			return SubCell.Invalid;
		}

		// NOTE: pos required to be in map bounds
		bool AnyActorsAt(MPos uv, CellLayer<InfluenceNode> layer)
		{
			return layer[uv] != null;
		}

		// NOTE: always includes transients with influence
		public bool AnyActorsAt(CPos a)
		{
			var uv = a.ToMPos(map);
			var layer = influence[a.Layer];
			if (!layer.Contains(uv))
				return false;

			return AnyActorsAt(uv, layer);
		}

		// NOTE: pos required to be in map bounds
		bool AnyActorsAt(MPos uv, CPos a, CellLayer<InfluenceNode> layer, SubCell sub, bool checkTransient)
		{
			var always = sub == SubCell.FullCell || sub == SubCell.Any;
			for (var i = layer[uv]; i != null; i = i.Next)
			{
				if (always || i.SubCell == sub || i.SubCell == SubCell.FullCell)
				{
					if (checkTransient)
						return true;

					var pos = i.Actor.TraitOrDefault<IPositionable>();
					if (pos == null || !pos.IsLeavingCell(a, i.SubCell))
						return true;
				}
			}

			return false;
		}

		// NOTE: can not check aircraft
		public bool AnyActorsAt(CPos a, SubCell sub, bool checkTransient = true)
		{
			var uv = a.ToMPos(map);
			var layer = influence[a.Layer];
			if (!layer.Contains(uv))
				return false;

			return AnyActorsAt(uv, a, layer, sub, checkTransient);
		}

		// NOTE: can not check aircraft
		bool AnyActorsAt(MPos uv, CellLayer<InfluenceNode> layer, SubCell sub, Func<Actor, bool> withCondition)
		{
			var always = sub == SubCell.FullCell || sub == SubCell.Any;
			for (var i = layer[uv]; i != null; i = i.Next)
				if ((always || i.SubCell == sub || i.SubCell == SubCell.FullCell) && !i.Actor.Disposed && withCondition(i.Actor))
					return true;

			return false;
		}

		// NOTE: can not check aircraft
		public bool AnyActorsAt(CPos a, SubCell sub, Func<Actor, bool> withCondition)
		{
			var uv = a.ToMPos(map);
			var layer = influence[a.Layer];
			if (!layer.Contains(uv))
				return false;

			return AnyActorsAt(uv, layer, sub, withCondition);
		}

		public void AddInfluence(Actor self, IOccupySpace ios)
		{
			Round17Footprint round17Footprint = new Round17Footprint(ios);
			for (int i = 0; i < round17Footprint.Count; i++)
			{
				(CPos, SubCell) tuple = round17Footprint.At(i);
				CPos item = tuple.Item1;
				SubCell item2 = tuple.Item2;
				MPos uv = item.ToMPos(map);
				CellLayer<InfluenceNode> cellLayer = influence[item.Layer];
				if (cellLayer.Contains(uv))
				{
					cellLayer[uv] = new InfluenceNode
					{
						Next = cellLayer[uv],
						SubCell = item2,
						Actor = self
					};
					Round17InfluenceChanged(item);
				}
			}
		}

		public void RemoveInfluence(Actor self, IOccupySpace ios)
		{
			Round17Footprint round17Footprint = new Round17Footprint(ios);
			for (int i = 0; i < round17Footprint.Count; i++)
			{
				CPos item = round17Footprint.At(i).Item1;
				MPos uv = item.ToMPos(map);
				CellLayer<InfluenceNode> cellLayer = influence[item.Layer];
				if (cellLayer.Contains(uv))
				{
					InfluenceNode influenceNode = cellLayer[uv];
					RemoveInfluenceInner(ref influenceNode, self);
					cellLayer[uv] = influenceNode;
					Round17InfluenceChanged(item);
				}
			}
		}

		static void RemoveInfluenceInner(ref InfluenceNode influenceNode, Actor toRemove)
		{
			if (influenceNode == null)
				return;

			RemoveInfluenceInner(ref influenceNode.Next, toRemove);

			if (influenceNode.Actor == toRemove)
				influenceNode = influenceNode.Next;
		}

		public void UpdateOccupiedCells(IOccupySpace ios)
		{
			if (CellUpdated != null)
			{
				Round17Footprint round17Footprint = new Round17Footprint(ios);
				for (int i = 0; i < round17Footprint.Count; i++)
				{
					Round8NotifyCellUpdated(CellUpdated, round17Footprint.At(i).Item1, this);
				}
			}
		}

		void ITick.Tick(Actor self)
		{
			PositionIndex index = round11Positions ?? (round11Positions = new PositionIndex(bins.Length));
			if (removeActorPosition.Count != 0)
			{
				Round11RemovePositions(index);
			}

			foreach (Actor item in addActorPosition)
			{
				WPos centerPosition = item.CenterPosition;
				int num = Math.Clamp(WorldCoordToBinIndex(centerPosition.X), 0, cols - 1);
				int num2 = Math.Clamp(WorldCoordToBinIndex(centerPosition.Y), 0, rows - 1) * cols + num;
				Bin bin = bins[num2];
				int num3 = num2 + 1;
				int num4 = Round11ActorBin(item, index);
				Round11StoreActorBin(item, index, (num4 == 0 || num4 == num3) ? num3 : (-1));
				bin.Actors.Add(item);
				if (!item.Round11BlockerKnown)
				{
					item.Round11CanBlockProjectiles = ProjectileLinePerformance.Traits(item).Blockers.Length != 0;
					item.Round11BlockerKnown = true;
				}

				if (item.Round11CanBlockProjectiles)
				{
					Bin bin2 = bin;
					(bin2.round11ProjectileBlockers ?? (bin2.round11ProjectileBlockers = new List<Actor>())).Add(item);
				}

				foreach (ProximityTrigger proximityTrigger in bin.ProximityTriggers)
				{
					proximityTrigger.Dirty = true;
				}
			}

			addActorPosition.Clear();
			foreach (KeyValuePair<int, CellTrigger> cellTrigger in cellTriggers)
			{
				cellTrigger.Value.Tick(this);
			}

			foreach (KeyValuePair<int, ProximityTrigger> proximityTrigger2 in proximityTriggers)
			{
				proximityTrigger2.Value.Tick(this);
			}
		}

		public int AddCellTrigger(CPos[] cells, Action<Actor> onEntry, Action<Actor> onExit)
		{
			var id = nextTriggerId++;
			var t = new CellTrigger(cells, onEntry, onExit);
			cellTriggers.Add(id, t);

			var layer = influence[0];
			foreach (var c in cells)
			{
				if (!layer.Contains(c))
					continue;

				if (!cellTriggerInfluence.ContainsKey(c))
					cellTriggerInfluence.Add(c, new List<CellTrigger>());

				cellTriggerInfluence[c].Add(t);
			}

			return id;
		}

		public void RemoveCellTrigger(int id)
		{
			if (!cellTriggers.TryGetValue(id, out var trigger))
				return;

			foreach (var c in trigger.Footprint)
			{
				if (!cellTriggerInfluence.ContainsKey(c))
					continue;

				cellTriggerInfluence[c].RemoveAll(t => t == trigger);
			}
		}

		public int AddProximityTrigger(WPos pos, WDist range, WDist vRange, Action<Actor> onEntry, Action<Actor> onExit)
		{
			var id = nextTriggerId++;
			var t = new ProximityTrigger(pos, range, vRange, onEntry, onExit);
			proximityTriggers.Add(id, t);

			foreach (var bin in BinsInBox(t.TopLeft, t.BottomRight))
				bin.ProximityTriggers.Add(t);

			return id;
		}

		public void RemoveProximityTrigger(int id)
		{
			if (!proximityTriggers.TryGetValue(id, out var t))
				return;

			foreach (var bin in BinsInBox(t.TopLeft, t.BottomRight))
				bin.ProximityTriggers.Remove(t);

			t.Dispose();
		}

		public void UpdateProximityTrigger(int id, WPos newPos, WDist newRange, WDist newVRange)
		{
			if (!proximityTriggers.TryGetValue(id, out var t))
				return;

			foreach (var bin in BinsInBox(t.TopLeft, t.BottomRight))
				bin.ProximityTriggers.Remove(t);

			t.Update(newPos, newRange, newVRange);

			foreach (var bin in BinsInBox(t.TopLeft, t.BottomRight))
				bin.ProximityTriggers.Add(t);
		}

		public void AddPosition(Actor a, IOccupySpace ios)
		{
			addActorPosition.Add(a);
		}

		public void RemovePosition(Actor a, IOccupySpace ios)
		{
			if (!a.IsInWorld)
			{
				addActorPosition.Remove(a);
			}

			removeActorPosition.Add(a);
		}

		public void UpdatePosition(Actor a, IOccupySpace ios)
		{
			RemovePosition(a, ios);
			AddPosition(a, ios);
		}

		int CellCoordToBinIndex(int cell)
		{
			return cell / info.BinSize;
		}

		int WorldCoordToBinIndex(int world)
		{
			return CellCoordToBinIndex(world / 1024);
		}

		Rectangle BinRectangleCoveringWorldArea(int worldLeft, int worldTop, int worldRight, int worldBottom)
		{
			var minCol = WorldCoordToBinIndex(worldLeft).Clamp(0, cols - 1);
			var minRow = WorldCoordToBinIndex(worldTop).Clamp(0, rows - 1);
			var maxCol = WorldCoordToBinIndex(worldRight).Clamp(0, cols - 1);
			var maxRow = WorldCoordToBinIndex(worldBottom).Clamp(0, rows - 1);
			return Rectangle.FromLTRB(minCol, minRow, maxCol, maxRow);
		}

		Bin BinAt(int binRow, int binCol)
		{
			return bins[binRow * cols + binCol];
		}

		IEnumerable<Bin> BinsInBox(WPos a, WPos b)
		{
			var left = Math.Min(a.X, b.X);
			var top = Math.Min(a.Y, b.Y);
			var right = Math.Max(a.X, b.X);
			var bottom = Math.Max(a.Y, b.Y);
			var region = BinRectangleCoveringWorldArea(left, top, right, bottom);
			var minCol = region.Left;
			var minRow = region.Top;
			var maxCol = region.Right;
			var maxRow = region.Bottom;
			for (var row = minRow; row <= maxRow; row++)
				for (var col = minCol; col <= maxCol; col++)
					yield return BinAt(row, col);
		}

		public IEnumerable<Actor> ActorsInBox(WPos a, WPos b)
		{
			// PERF: Inline BinsInBox here to avoid allocations as this method is called often.
			var left = Math.Min(a.X, b.X);
			var top = Math.Min(a.Y, b.Y);
			var right = Math.Max(a.X, b.X);
			var bottom = Math.Max(a.Y, b.Y);
			var region = BinRectangleCoveringWorldArea(left, top, right, bottom);
			var minCol = region.Left;
			var minRow = region.Top;
			var maxCol = region.Right;
			var maxRow = region.Bottom;
			for (var row = minRow; row <= maxRow; row++)
			{
				for (var col = minCol; col <= maxCol; col++)
				{
					foreach (var actor in BinAt(row, col).Actors)
					{
						if (actor.IsInWorld)
						{
							var c = actor.CenterPosition;
							if (left <= c.X && c.X <= right && top <= c.Y && c.Y <= bottom)
								yield return actor;
						}
					}
				}
			}
		}

		public struct CellActorCursor
		{
			private InfluenceNode node;
			private Actor current;
			public Actor Current => current;

			public static CellActorCursor Create(ActorMap map, CPos cell)
			{
				MPos uv = cell.ToMPos(map.map);
				CellLayer<InfluenceNode> cellLayer = map.influence[cell.Layer];
				return new CellActorCursor
				{
					node = (cellLayer.Contains(uv) ? cellLayer[uv] : null)
				};
			}

			public bool MoveNext()
			{
				while (node != null)
				{
					current = node.Actor;
					node = node.Next;
					if (!current.Disposed)
					{
						return true;
					}
				}

				return false;
			}
		}

		internal struct GroundBlocker
		{
			public Actor Actor;
			public ICrushable[] Crushables;
			public int TraitVersion;
			public bool CanMove;
			public bool Moving;
			public bool AllowsSharing;
			public bool round13KnownEmpty;
			public bool round18HasSolid;
			public LongBitSet<PlayerBitMask> round18Allies;
			public Locomotor.CellCache round18Solid;
		}

		private sealed class PositionIndex
		{
			public Dictionary<Actor, int> OtherWorldBins;
			public readonly bool[] BinMarked;
			public readonly List<int> AffectedBins = new List<int>();
			public PositionIndex(int count)
			{
				BinMarked = new bool[count];
			}
		}

		internal struct Round15MobileCrowd
		{
			public long ActorVersion;
			public Player MovableOwner;
			public CellFlag Flags;
			public bool AllMovable;
			public bool HasFreeSubCell;
			public bool Valid;
		}

		private struct Round17Footprint
		{
			private readonly (CPos, SubCell) first;
			private readonly (CPos, SubCell) second;
			private readonly (CPos, SubCell)[] other;
			public readonly int Count;
			public Round17Footprint(IOccupySpace space)
			{
				if (space != null && space.GetType() == typeof(Mobile))
				{
					Mobile mobile = (Mobile)space;
					CPos fromCell = mobile.FromCell;
					CPos toCell = mobile.ToCell;
					SubCell fromSubCell = mobile.FromSubCell;
					SubCell toSubCell = mobile.ToSubCell;
					Count = ((!(fromCell != toCell) || mobile.Info.LocomotorInfo.SharesCell) ? 1 : 2);
					first = ((fromCell != toCell && Count == 1) ? (toCell, toSubCell) : (fromCell, fromSubCell));
					second = (toCell, toSubCell);
					other = null;
				}
				else
				{
					other = space.OccupiedCells();
					Count = other.Length;
					first = default;
					second = default;
				}
			}

			public (CPos, SubCell) At(int index)
			{
				if (other == null)
				{
					if (index != 0)
					{
						return second;
					}

					return first;
				}

				return other[index];
			}
		}

		internal struct Round18Occupants
		{
			private readonly SubCell subCell;
			private InfluenceNode next;
			public Actor Current { get; private set; }

			public Round18Occupants(ActorMap actorMap, CPos cell, SubCell subCell)
			{
				this.subCell = subCell;
				MPos uv = cell.ToMPos(actorMap.map);
				CellLayer<InfluenceNode> cellLayer = actorMap.influence[cell.Layer];
				next = (cellLayer.Contains(uv) ? cellLayer[uv] : null);
				Current = null;
			}

			public bool MoveNext()
			{
				while (next != null)
				{
					InfluenceNode influenceNode = next;
					next = influenceNode.Next;
					if (!influenceNode.Actor.Disposed && (subCell == SubCell.FullCell || subCell == SubCell.Any || influenceNode.SubCell == SubCell.FullCell || influenceNode.SubCell == subCell))
					{
						Current = influenceNode.Actor;
						return true;
					}
				}

				return false;
			}
		}

		private GroundBlocker[] round8GroundBlockers;

		private PositionIndex round11Positions;

		private const int Round11Unplaced = 0;

		private const int Round11MultipleBins = -1;

		private Round15MobileCrowd[] round15Crowds;

		private List<Actor> round18CrushScratch;

		public Rectangle CircleQueryBins(WPos origin, WDist radius)
		{
			return BinRectangleCoveringWorldArea(Math.Min(origin.X - radius.Length, origin.X + radius.Length), Math.Min(origin.Y - radius.Length, origin.Y + radius.Length), Math.Max(origin.X - radius.Length, origin.X + radius.Length), Math.Max(origin.Y - radius.Length, origin.Y + radius.Length));
		}

		public List<Actor> CircleQueryBin(int row, int col)
		{
			return bins[row * cols + col].Actors;
		}

		public IEnumerable<Actor> ActorsInCircle(WPos origin, WDist radius)
		{
			return new CircleQuery(this, origin, radius);
		}

		private int Round8GroundIndex(CPos cell)
		{
			int2 mapSize = map.MapSize;
			if (cell.Layer != 0 || (uint)cell.X >= (uint)mapSize.X || (uint)cell.Y >= (uint)mapSize.Y)
			{
				return -1;
			}

			return cell.Y * mapSize.X + cell.X;
		}

		private static void Round8NotifyCellUpdated(Action<CPos> listeners, CPos cell, ActorMap self)
		{
			GroundBlocker[] array = self.round8GroundBlockers;
			Round15MobileCrowd[] array2 = self.round15Crowds;
			if (array != null || array2 != null)
			{
				int num = self.Round8GroundIndex(cell);
				if (num >= 0)
				{
					if (array != null && (array[num].round13KnownEmpty || array[num].Actor != null))
					{
						array[num] = default;
					}

					if (array2 != null)
					{
						array2[num].Valid = false;
					}
				}
			}

			listeners?.Invoke(cell);
		}

		internal bool Round8TryReadGroundBlocker(CPos cell, out GroundBlocker blocker)
		{
			blocker = default;
			int num = Round8GroundIndex(cell);
			if (num < 0 || GetType() != typeof(ActorMap) || map.Grid.Type != MapGridType.Rectangular)
			{
				return false;
			}

			GroundBlocker[] array = round8GroundBlockers;
			if (array != null)
			{
				ref GroundBlocker reference = ref array[num];
				if (reference.round13KnownEmpty)
				{
					return true;
				}

				if (reference.Actor != null && !reference.Actor.Disposed && reference.Actor.TraitQueryVersion == reference.TraitVersion)
				{
					blocker = reference;
					return true;
				}
			}

			CellLayer<InfluenceNode> cellLayer = influence[0];
			MPos uv = cell.ToMPos(map);
			if (!cellLayer.Contains(uv))
			{
				return false;
			}

			InfluenceNode influenceNode = cellLayer[uv];
			if (influenceNode == null)
			{
				if (array != null)
				{
					array[num].round13KnownEmpty = true;
				}

				return true;
			}

			Actor actor = influenceNode.Actor;
			if (influenceNode.Next != null || actor.Disposed || actor.OccupiesSpace?.GetType() != typeof(Mobile) || map.Grid.SubCellOffsets.Length <= 2)
			{
				return false;
			}

			BlockingTraits blockingTraits = BlockingTraits.For(actor);
			if (!blockingTraits.UsesNativeCrushables() || blockingTraits.HasTemporaryBlocker)
			{
				return false;
			}

			Mobile mobile = (Mobile)actor.OccupiesSpace;
			bool flag = !mobile.IsTraitDisabled && !mobile.IsTraitPaused && !mobile.IsImmovable;
			blocker = new GroundBlocker
			{
				Actor = actor,
				Crushables = blockingTraits.Crushable,
				TraitVersion = actor.TraitQueryVersion,
				CanMove = flag,
				Moving = (flag && mobile.CurrentMovementTypes.HasMovementType(MovementType.Horizontal)),
				AllowsSharing = (influenceNode.SubCell != SubCell.FullCell)
			};
			if (array == null)
			{
				array = (round8GroundBlockers = new GroundBlocker[map.MapSize.X * map.MapSize.Y]);
			}

			array[num] = blocker;
			return true;
		}

		internal Rectangle Round11QueryBins(int left, int top, int right, int bottom)
		{
			return BinRectangleCoveringWorldArea(left, top, right, bottom);
		}

		internal List<Actor> Round11BlockersInBin(int row, int col)
		{
			return bins[row * cols + col].round11ProjectileBlockers;
		}

		private int Round11ActorBin(Actor actor, PositionIndex index)
		{
			if (actor.World.ActorMap == this)
			{
				return actor.Round11ActorMapBin;
			}

			if (index.OtherWorldBins == null || !index.OtherWorldBins.TryGetValue(actor, out var value))
			{
				return 0;
			}

			return value;
		}

		private void Round11StoreActorBin(Actor actor, PositionIndex index, int value)
		{
			if (actor.World.ActorMap == this)
			{
				actor.Round11ActorMapBin = value;
			}
			else if (value == 0)
			{
				index.OtherWorldBins?.Remove(actor);
			}
			else
			{
				(index.OtherWorldBins ?? (index.OtherWorldBins = new Dictionary<Actor, int>()))[actor] = value;
			}
		}

		private void Round11RemovePositions(PositionIndex index)
		{
			bool flag = false;
			foreach (Actor item in removeActorPosition)
			{
				int num = Round11ActorBin(item, index);
				if (num != 0)
				{
					if (num == -1)
					{
						flag = true;
					}
					else if (!index.BinMarked[num - 1])
					{
						index.BinMarked[num - 1] = true;
						index.AffectedBins.Add(num - 1);
					}

					Round11StoreActorBin(item, index, 0);
				}
			}

			if (flag)
			{
				Bin[] array = bins;
				foreach (Bin bin in array)
				{
					Round11RemoveFromBin(bin);
				}
			}
			else
			{
				foreach (int affectedBin in index.AffectedBins)
				{
					Round11RemoveFromBin(bins[affectedBin]);
				}
			}

			foreach (int affectedBin2 in index.AffectedBins)
			{
				index.BinMarked[affectedBin2] = false;
			}

			index.AffectedBins.Clear();
			removeActorPosition.Clear();
		}

		private void Round11RemoveFromBin(Bin bin)
		{
			if (bin.Actors.RemoveAll(actorShouldBeRemoved) == 0)
			{
				return;
			}

			bin.round11ProjectileBlockers?.RemoveAll(actorShouldBeRemoved);
			foreach (ProximityTrigger proximityTrigger in bin.ProximityTriggers)
			{
				proximityTrigger.Dirty = true;
			}
		}

		internal bool Round14GroundVacant(CPos cell)
		{
			int num = Round8GroundIndex(cell);
			if (num < 0 || GetType() != typeof(ActorMap) || map.Grid.Type != MapGridType.Rectangular)
			{
				return false;
			}

			GroundBlocker[] array = round8GroundBlockers;
			if (array != null)
			{
				ref GroundBlocker reference = ref array[num];
				if (reference.round13KnownEmpty)
				{
					return true;
				}

				if (reference.Actor != null)
				{
					return false;
				}
			}

			CellLayer<InfluenceNode> cellLayer = influence[0];
			MPos uv = cell.ToMPos(map);
			if (!cellLayer.Contains(uv) || cellLayer[uv] != null)
			{
				return false;
			}

			if (array != null)
			{
				array[num].round13KnownEmpty = true;
			}

			return true;
		}

		internal SubCell Round14AvailableSubCell(Locomotor locomotor, Actor mover, CPos cell, BlockedByActor check, SubCell preferred, Actor ignore, bool sharesCell)
		{
			MPos uv = cell.ToMPos(map);
			CellLayer<InfluenceNode> cellLayer = influence[cell.Layer];
			if (!cellLayer.Contains(uv))
			{
				if (!sharesCell)
				{
					return SubCell.FullCell;
				}

				if (preferred != SubCell.Any)
				{
					return preferred;
				}

				return SubCell.First;
			}

			if (!sharesCell)
			{
				if (!Round14HasBlocker(cellLayer[uv], locomotor, mover, cell, SubCell.FullCell, check, ignore))
				{
					return SubCell.FullCell;
				}

				return SubCell.Invalid;
			}

			if (preferred != SubCell.Any && !Round14HasBlocker(cellLayer[uv], locomotor, mover, cell, preferred, check, ignore))
			{
				return preferred;
			}

			if (cellLayer[uv] == null)
			{
				return map.Grid.DefaultSubCell;
			}

			for (byte b = 1; b < map.Grid.SubCellOffsets.Length; b++)
			{
				if ((uint)b != (uint)preferred && !Round14HasBlocker(cellLayer[uv], locomotor, mover, cell, (SubCell)b, check, ignore))
				{
					return (SubCell)b;
				}
			}

			return SubCell.Invalid;
		}

		private static bool Round14HasBlocker(InfluenceNode head, Locomotor locomotor, Actor mover, CPos cell, SubCell sub, BlockedByActor check, Actor ignore)
		{
			bool flag = sub == SubCell.Any || sub == SubCell.FullCell;
			for (InfluenceNode influenceNode = head; influenceNode != null; influenceNode = influenceNode.Next)
			{
				if ((flag || influenceNode.SubCell == sub || influenceNode.SubCell == SubCell.FullCell) && !influenceNode.Actor.Disposed && locomotor.Round14BlocksSubCell(mover, influenceNode.Actor, ignore, cell, check))
				{
					return true;
				}
			}

			return false;
		}

		internal void Round15NotifyAt(Actor mover, CPos cell)
		{
			MPos uv = cell.ToMPos(map);
			CellLayer<InfluenceNode> cellLayer = influence[cell.Layer];
			if (!cellLayer.Contains(uv))
			{
				return;
			}

			for (InfluenceNode influenceNode = cellLayer[uv]; influenceNode != null; influenceNode = influenceNode.Next)
			{
				if (!influenceNode.Actor.Disposed)
				{
					BlockingTraits.Round15Notify(influenceNode.Actor, mover);
				}
			}
		}

		internal bool Round15TryReadCrowd(CPos cell, long actorVersion, out Round15MobileCrowd crowd)
		{
			crowd = default;
			int num = Round8GroundIndex(cell);
			if (num < 0 || map.Grid.Type != MapGridType.Rectangular || GetType() != typeof(ActorMap))
			{
				return false;
			}

			Round15MobileCrowd[] array = round15Crowds;
			if (array != null && array[num].Valid && array[num].ActorVersion == actorVersion)
			{
				crowd = array[num];
				return true;
			}

			MPos uv = cell.ToMPos(map);
			CellLayer<InfluenceNode> cellLayer = influence[0];
			InfluenceNode influenceNode = (cellLayer.Contains(uv) ? cellLayer[uv] : null);
			int num2 = map.Grid.SubCellOffsets.Length;
			if (influenceNode?.Next == null || influenceNode.Actor.OccupiesSpace?.GetType() != typeof(Mobile) || num2 <= 2 || num2 > 63)
			{
				return false;
			}

			ulong num3 = (ulong)((1L << num2) - 2);
			ulong num4 = 0uL;
			CellFlag cellFlag = CellFlag.HasFreeSpace;
			bool flag = true;
			bool flag2 = false;
			Player player = null;
			for (InfluenceNode influenceNode2 = influenceNode; influenceNode2 != null; influenceNode2 = influenceNode2.Next)
			{
				Actor actor = influenceNode2.Actor;
				if (actor.Disposed || actor.OccupiesSpace?.GetType() != typeof(Mobile))
				{
					return false;
				}

				Mobile mobile = (Mobile)actor.OccupiesSpace;
				BlockingTraits blockingTraits = BlockingTraits.For(actor);
				if (!blockingTraits.UsesNativeCrushables() || blockingTraits.HasTemporaryBlocker)
				{
					return false;
				}

				if (influenceNode2.SubCell == SubCell.FullCell)
				{
					num4 = num3;
				}
				else if ((int)influenceNode2.SubCell > 0 && (int)influenceNode2.SubCell < num2)
				{
					num4 |= (ulong)(1L << (int)influenceNode2.SubCell);
				}

				bool flag3 = !mobile.IsTraitDisabled && !mobile.IsTraitPaused && !mobile.IsImmovable;
				cellFlag = (CellFlag)((uint)cellFlag | (uint)((flag3 && mobile.CurrentMovementTypes.HasMovementType(MovementType.Horizontal)) ? 1 : 2));
				if (blockingTraits.Crushable.Length != 0)
				{
					cellFlag |= CellFlag.HasCrushableActor;
				}

				if (flag3)
				{
					cellFlag |= CellFlag.HasMovableActor;
					flag2 |= player != null && player != actor.Owner;
					player = actor.Owner;
				}
				else
				{
					flag = false;
				}
			}

			bool flag4 = (num4 & num3) != num3;
			if (flag && (flag2 || player == null) && !flag4)
			{
				return false;
			}

			crowd = new Round15MobileCrowd
			{
				ActorVersion = actorVersion,
				MovableOwner = (flag2 ? null : player),
				Flags = cellFlag,
				AllMovable = flag,
				HasFreeSubCell = flag4,
				Valid = true
			};
			if (array == null)
			{
				array = (round15Crowds = new Round15MobileCrowd[map.MapSize.X * map.MapSize.Y]);
			}

			array[num] = crowd;
			return true;
		}

		private void Round17InfluenceChanged(CPos cell)
		{
			if (cellTriggerInfluence.TryGetValue(cell, out var value))
			{
				foreach (CellTrigger item in value)
				{
					item.Dirty = true;
				}
			}

			Round8NotifyCellUpdated(CellUpdated, cell, this);
		}

		internal bool Round18TrySharedPassability(CPos cell, World world, bool sharesCell, bool canCrush, out Locomotor.CellCache result)
		{
			result = default;
			GroundBlocker[] array = round8GroundBlockers;
			if (array == null)
			{
				return false;
			}

			int num = Round8GroundIndex(cell);
			if (num < 0)
			{
				return false;
			}

			ref GroundBlocker reference = ref array[num];
			if (reference.round13KnownEmpty)
			{
				result = new Locomotor.CellCache(default, CellFlag.HasFreeSpace);
				return true;
			}

			Actor actor = reference.Actor;
			if (actor == null || actor.Disposed || actor.TraitQueryVersion != reference.TraitVersion)
			{
				return false;
			}

			if (sharesCell && reference.AllowsSharing)
			{
				result = new Locomotor.CellCache(default, CellFlag.HasFreeSpace);
				return true;
			}

			bool flag = reference.Crushables.Length != 0;
			if (canCrush & flag)
			{
				return false;
			}

			LongBitSet<PlayerBitMask> longBitSet = (reference.CanMove ? actor.Owner.AlliedPlayersMask : world.NoPlayersMask);
			if (!reference.round18HasSolid || !reference.round18Allies.Equals(longBitSet))
			{
				CellFlag cellFlag = (reference.Moving ? CellFlag.HasMovingActor : CellFlag.HasStationaryActor);
				if (reference.CanMove)
				{
					cellFlag |= CellFlag.HasMovableActor;
				}

				if (flag)
				{
					cellFlag |= CellFlag.HasCrushableActor;
				}

				reference.round18Solid = new Locomotor.CellCache(world.AllPlayersMask.Except(longBitSet), cellFlag, world.NoPlayersMask);
				reference.round18Allies = longBitSet;
				reference.round18HasSolid = true;
			}

			result = reference.round18Solid;
			return true;
		}

		internal List<Actor> Round18RentCrushOccupants()
		{
			List<Actor> list = round18CrushScratch;
			round18CrushScratch = null;
			if (list == null)
			{
				list = new List<Actor>();
			}

			return list;
		}

		internal void Round18ReturnCrushOccupants(List<Actor> scratch)
		{
			scratch.Clear();
			if (round18CrushScratch == null)
			{
				round18CrushScratch = scratch;
			}
		}
	}

	public static class ActorMapWorldExts
	{
		/// <summary>
		/// Returns an array of custom movement layers.
		/// The <see cref="ICustomMovementLayer.Index"/> of a layer is used to index into this array.
		/// This array may contain null entries for layers which are not present in the world.
		/// This array is guaranteed to have a length of at least one. Index 0 is always null.
		/// Index 0 is kept null as layer 0 is used for the ground layer, consumers can combine
		/// the ground layer and custom layers into a single array for easy indexing.
		/// </summary>
		public static ICustomMovementLayer[] GetCustomMovementLayers(this World world)
		{
			return ((ActorMap)world.ActorMap).CustomMovementLayers;
		}
	}
}
