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
using OpenRA.Mods.Common.Pathfinder;
using OpenRA.Primitives;
using OpenRA.Support;
using OpenRA.Traits;
using OpenRA.Mods.Common.Round3Performance;
using OpenRA.Mods.Common.Round5Performance;

namespace OpenRA.Mods.Common.Traits
{
	[Flags]
	public enum CellFlag : byte
	{
		HasFreeSpace = 0,
		HasMovingActor = 1,
		HasStationaryActor = 2,
		HasMovableActor = 4,
		HasCrushableActor = 8,
		HasTemporaryBlocker = 16,
		HasTransitOnlyActor = 32,
	}

	public static class LocomoterExts
	{
		public static bool HasCellFlag(this CellFlag c, CellFlag cellFlag)
		{
			// PERF: Enum.HasFlag is slower and requires allocations.
			return (c & cellFlag) == cellFlag;
		}

		public static bool HasMovementType(this MovementType m, MovementType movementType)
		{
			// PERF: Enum.HasFlag is slower and requires allocations.
			return (m & movementType) == movementType;
		}
	}

	public static class CustomMovementLayerType
	{
		public const byte Tunnel = 1;
		public const byte Subterranean = 2;
		public const byte Jumpjet = 3;
		public const byte ElevatedBridge = 4;
	}

	[TraitLocation(SystemActors.World | SystemActors.EditorWorld)]
	[Desc("Used by Mobile. Attach these to the world actor. You can have multiple variants by adding @suffixes.")]
	public class LocomotorInfo : TraitInfo
	{
		[Desc("Locomotor ID.")]
		public readonly string Name = "default";

		public readonly int WaitAverage = 40;

		public readonly int WaitSpread = 10;

		[Desc("Allow multiple (infantry) units in one cell.")]
		public readonly bool SharesCell = false;

		[Desc("Can the actor be ordered to move in to shroud?")]
		public readonly bool MoveIntoShroud = true;

		[Desc("e.g. crate, wall, infantry")]
		public readonly BitSet<CrushClass> Crushes = default(BitSet<CrushClass>);

		[Desc("Types of damage that are caused while crushing. Leave empty for no damage types.")]
		public readonly BitSet<DamageType> CrushDamageTypes = default(BitSet<DamageType>);

		[FieldLoader.LoadUsing(nameof(LoadSpeeds), true)]
		[Desc("Lower the value on rough terrain. Leave out entries for impassable terrain.")]
		public readonly Dictionary<string, TerrainInfo> TerrainSpeeds;

		protected static object LoadSpeeds(MiniYaml y)
		{
			var ret = new Dictionary<string, TerrainInfo>();
			foreach (var t in y.ToDictionary()["TerrainSpeeds"].Nodes)
			{
				var speed = FieldLoader.GetValue<int>("speed", t.Value.Value);
				if (speed > 0)
				{
					var nodesDict = t.Value.ToDictionary();
					var cost = (nodesDict.ContainsKey("PathingCost")
						? FieldLoader.GetValue<short>("cost", nodesDict["PathingCost"].Value)
						: 10000 / speed);
					ret.Add(t.Key, new TerrainInfo(speed, (short)cost));
				}
			}

			return ret;
		}

		public class TerrainInfo
		{
			public static readonly TerrainInfo Impassable = new TerrainInfo();

			public readonly short Cost;
			public readonly int Speed;

			public TerrainInfo()
			{
				Cost = PathGraph.MovementCostForUnreachableCell;
				Speed = 0;
			}

			public TerrainInfo(int speed, short cost)
			{
				Speed = speed;
				Cost = cost;
			}
		}

		public virtual bool DisableDomainPassabilityCheck => false;

		public override object Create(ActorInitializer init) { return new Locomotor(init.Self, this); }
	}

	public class Locomotor : IWorldLoaded
	{
		internal readonly struct CellCache
		{
			public readonly LongBitSet<PlayerBitMask> Immovable;
			public readonly LongBitSet<PlayerBitMask> Crushable;
			public readonly CellFlag CellFlag;

			public CellCache(LongBitSet<PlayerBitMask> immovable, CellFlag cellFlag, LongBitSet<PlayerBitMask> crushable = default(LongBitSet<PlayerBitMask>))
			{
				Immovable = immovable;
				Crushable = crushable;
				CellFlag = cellFlag;
			}
		}

		public readonly LocomotorInfo Info;
		public readonly uint MovementClass;

		readonly LocomotorInfo.TerrainInfo[] terrainInfos;
		readonly World world;
		readonly HashSet<CPos> dirtyCells = new HashSet<CPos>();
		readonly bool sharesCell;

		CellLayer<short>[] cellsCost;
		CellLayer<CellCache>[] blockingCache;

		IActorMap actorMap;

		public Locomotor(Actor self, LocomotorInfo info)
		{
			Info = info;
			sharesCell = info.SharesCell;
			world = self.World;

			var terrainInfo = world.Map.Rules.TerrainInfo;
			terrainInfos = new LocomotorInfo.TerrainInfo[terrainInfo.TerrainTypes.Length];
			for (var i = 0; i < terrainInfos.Length; i++)
				if (!info.TerrainSpeeds.TryGetValue(terrainInfo.TerrainTypes[i].Type, out terrainInfos[i]))
					terrainInfos[i] = LocomotorInfo.TerrainInfo.Impassable;

			MovementClass = (uint)terrainInfos.Select(ti => ti.Cost != PathGraph.MovementCostForUnreachableCell).ToBits();
		}

		public short MovementCostForCell(CPos cell)
		{
			return MovementCostForCell(cell, null);
		}

		short MovementCostForCell(CPos cell, CPos? fromCell)
		{
			if (!world.Map.Contains(cell))
				return PathGraph.MovementCostForUnreachableCell;

			// Prevent units from jumping over height discontinuities.
			if (fromCell != null && cell.Layer == 0 && fromCell.Value.Layer == 0 && world.Map.Grid.MaximumTerrainHeight > 0)
			{
				var heightLayer = world.Map.Height;
				if (Math.Abs(heightLayer[cell] - heightLayer[fromCell.Value]) > 1)
					return PathGraph.MovementCostForUnreachableCell;
			}

			return cellsCost[cell.Layer][cell];
		}

		public int MovementSpeedForCell(CPos cell)
		{
			byte b = ((cell.Layer == 0) ? world.Map.GetTerrainIndex(cell) : ActorMapWorldExts.GetCustomMovementLayers(world)[cell.Layer].GetTerrainIndex(cell));
			return terrainInfos[b].Speed;
		}

		public short MovementCostToEnterCell(Actor actor, CPos srcNode, CPos destNode, BlockedByActor check, Actor ignoreActor)
		{
			var cellCost = MovementCostForCell(destNode, srcNode);

			if (cellCost == PathGraph.MovementCostForUnreachableCell ||
				!CanMoveFreelyInto(actor, destNode, check, ignoreActor))
				return PathGraph.MovementCostForUnreachableCell;

			return cellCost;
		}

		// Determines whether the actor is blocked by other Actors
		public bool CanMoveFreelyInto(Actor actor, CPos cell, BlockedByActor check, Actor ignoreActor)
		{
			return CanMoveFreelyInto(actor, cell, SubCell.FullCell, check, ignoreActor);
		}

		public bool CanMoveFreelyInto(Actor actor, CPos cell, SubCell subCell, BlockedByActor check, Actor ignoreActor)
		{
			// If the check allows: We are not blocked by transient actors.
			if (check == BlockedByActor.None)
				return true;

			var cellCache = GetCache(cell);
			var cellFlag = cellCache.CellFlag;

			// No actor in the cell or free SubCell.
			if (cellFlag == CellFlag.HasFreeSpace)
				return true;

			// If actor is null we're just checking what would happen theoretically.
			// In such a scenario - we'll just assume any other actor in the cell will block us by default.
			// If we have a real actor, we can then perform the extra checks that allow us to avoid being blocked.
			if (actor == null)
				return false;

			// All actors that may be in the cell can be crushed.
			if (cellCache.Crushable.Overlaps(actor.Owner.PlayerMask))
				return true;

			// If the check allows: We are not blocked by moving units.
			if (check <= BlockedByActor.Stationary && !cellFlag.HasCellFlag(CellFlag.HasStationaryActor))
				return true;

			// If the check allows: We are not blocked by units that we can force to move out of the way.
			if (check <= BlockedByActor.Immovable && !cellCache.Immovable.Overlaps(actor.Owner.PlayerMask))
				return true;

			// Cache doesn't account for ignored actors, temporary blockers, or subcells - these must use the slow path.
			if (ignoreActor == null && !cellFlag.HasCellFlag(CellFlag.HasTemporaryBlocker) && subCell == SubCell.FullCell)
			{
				// We already know there are uncrushable actors in the cell so we are always blocked.
				if (check == BlockedByActor.All)
					return false;

				// We already know there are either immovable or stationary actors which the check does not allow.
				if (!cellFlag.HasCellFlag(CellFlag.HasCrushableActor))
					return false;

				// All actors in the cell are immovable and some cannot be crushed.
				if (!cellFlag.HasCellFlag(CellFlag.HasMovableActor))
					return false;

				// All actors in the cell are stationary and some cannot be crushed.
				if (check == BlockedByActor.Stationary && !cellFlag.HasCellFlag(CellFlag.HasMovingActor))
					return false;
			}

			var otherActors = subCell == SubCell.FullCell ? world.ActorMap.GetActorsAt(cell) : world.ActorMap.GetActorsAt(cell, subCell);
			foreach (var otherActor in otherActors)
				if (IsBlockedBy(actor, otherActor, ignoreActor, cell, check, cellFlag))
					return false;

			return true;
		}

		public bool CanStayInCell(CPos cell)
		{
			if (!world.Map.Contains(cell))
				return false;

			return !GetCache(cell).CellFlag.HasCellFlag(CellFlag.HasTransitOnlyActor);
		}

		public SubCell GetAvailableSubCell(Actor self, CPos cell, BlockedByActor check, SubCell preferredSubCell = SubCell.Any, Actor ignoreActor = null)
		{
			if (MovementCostForCell(cell) == short.MaxValue)
			{
				return SubCell.Invalid;
			}

			if (check > BlockedByActor.None)
			{
				if (cell.Layer == 0 && world.Map.Grid.Type == MapGridType.Rectangular && this.actorMap is ActorMap actorMap && actorMap.GetType() == typeof(ActorMap))
				{
					return actorMap.Round14AvailableSubCell(this, self, cell, check, preferredSubCell, ignoreActor, sharesCell);
				}

				return Round14GetCustomSubCell(self, cell, check, preferredSubCell, ignoreActor);
			}

			if (sharesCell)
			{
				return world.ActorMap.FreeSubCell(cell, preferredSubCell);
			}

			if (!world.ActorMap.AnyActorsAt(cell, SubCell.FullCell))
			{
				return SubCell.FullCell;
			}

			return SubCell.Invalid;
		}

		bool IsBlockedBy(Actor actor, Actor otherActor, Actor ignoreActor, CPos cell, BlockedByActor check, CellFlag cellFlag)
		{
			if (otherActor == ignoreActor)
				return false;

			// If the check allows: We are not blocked by units that we can force to move out of the way.
			if (check <= BlockedByActor.Immovable && cellFlag.HasCellFlag(CellFlag.HasMovableActor) &&
				actor.Owner.RelationshipWith(otherActor.Owner) == PlayerRelationship.Ally)
			{
				if (otherActor.OccupiesSpace is Mobile mobile && !mobile.IsTraitDisabled && !mobile.IsTraitPaused && !mobile.IsImmovable)
					return false;
			}

			// If the check allows: we are not blocked by moving units.
			if (check <= BlockedByActor.Stationary && cellFlag.HasCellFlag(CellFlag.HasMovingActor) &&
				IsMoving(actor, otherActor))
				return false;

			if (cellFlag.HasCellFlag(CellFlag.HasTemporaryBlocker))
			{
				// If there is a temporary blocker in our path, but we can remove it, we are not blocked.
				var temporaryBlocker = otherActor.TraitOrDefault<ITemporaryBlocker>();
				if (temporaryBlocker != null && temporaryBlocker.CanRemoveBlockage(otherActor, actor))
					return false;
			}

			if (cellFlag.HasCellFlag(CellFlag.HasTransitOnlyActor))
			{
				// Transit only tiles should not block movement
				if (otherActor.OccupiesSpace is Building building && building.TransitOnlyCells().Contains(cell))
					return false;
			}

			// If we cannot crush the other actor in our way, we are blocked.
			if (!cellFlag.HasCellFlag(CellFlag.HasCrushableActor) || Info.Crushes.IsEmpty)
				return true;

			// If the other actor in our way cannot be crushed, we are blocked.
			// PERF: Avoid LINQ.
			var crushables = otherActor.TraitsImplementing<ICrushable>();
			foreach (var crushable in crushables)
				if (crushable.CrushableBy(otherActor, actor, Info.Crushes))
					return false;

			return true;
		}

		static bool IsMoving(Actor self, Actor other)
		{
			// PERF: Because we can be sure that OccupiesSpace is Mobile here we can save some performance by avoiding querying for the trait.
			if (!(other.OccupiesSpace is Mobile otherMobile) || !otherMobile.CurrentMovementTypes.HasMovementType(MovementType.Horizontal))
				return false;

			// PERF: Same here.
			return self.OccupiesSpace is Mobile;
		}

		public void WorldLoaded(World w, WorldRenderer wr)
		{
			Map map = w.Map;
			actorMap = w.ActorMap;
			actorMap.CellUpdated += CellUpdated;
			cellsCost = new CellLayer<short>[1]
			{
				new CellLayer<short>(map)
			};
			blockingCache = new CellLayer<CellCache>[1]
			{
				new CellLayer<CellCache>(map)
			};
			foreach (CPos allCell in map.AllCells)
			{
				UpdateCellCost(allCell);
			}

			map.CustomTerrain.CellEntryChanged += UpdateCellCost;
			map.Tiles.CellEntryChanged += UpdateCellCost;
			w.AddFrameEndTask((World _) =>
			{
				ICustomMovementLayer[] customMovementLayers = ActorMapWorldExts.GetCustomMovementLayers(world);
				Array.Resize(ref cellsCost, customMovementLayers.Length);
				Array.Resize(ref blockingCache, customMovementLayers.Length);
				ICustomMovementLayer[] array = customMovementLayers;
				foreach (ICustomMovementLayer customMovementLayer in array)
				{
					if (customMovementLayer != null)
					{
						CellLayer<short> cellLayer = new CellLayer<short>(map);
						cellsCost[customMovementLayer.Index] = cellLayer;
						blockingCache[customMovementLayer.Index] = new CellLayer<CellCache>(map);
						foreach (CPos allCell2 in map.AllCells)
						{
							byte terrainIndex = customMovementLayer.GetTerrainIndex(allCell2);
							short value = short.MaxValue;
							if (terrainIndex != byte.MaxValue)
							{
								value = terrainInfos[terrainIndex].Cost;
							}

							cellLayer[allCell2] = value;
						}
					}
				}
			});
		}

		private CellCache GetCache(CPos cell)
		{
			int num = GroundCacheIndex(cell);
			if (num >= 0)
			{
				if (round6DirtyGround[num] != 0)
				{
					round6DirtyGround[num] = 0;
					if (actorMap.GetType() == typeof(ActorMap) && ((ActorMap)actorMap).Round18TrySharedPassability(cell, world, sharesCell, !Info.Crushes.IsEmpty, out var result))
					{
						blockingCache[0][cell] = result;
						return result;
					}

					UpdateCellBlocking(cell);
				}
			}
			else if (dirtyCells.Remove(cell))
			{
				UpdateCellBlocking(cell);
			}

			return blockingCache[cell.Layer][cell];
		}

		private void CellUpdated(CPos cell)
		{
			if (round6DirtyGround == null && cell.Layer == 0 && world.Map.Grid.Type == MapGridType.Rectangular)
			{
				round6GroundWidth = world.Map.MapSize.X;
				round6GroundHeight = world.Map.MapSize.Y;
				round6DirtyGround = new byte[round6GroundWidth * round6GroundHeight];
			}

			int num = GroundCacheIndex(cell);
			if (num >= 0)
			{
				round6DirtyGround[num] = 1;
			}
			else
			{
				dirtyCells.Add(cell);
			}
		}

		private void UpdateCellCost(CPos cell)
		{
			byte b = ((cell.Layer == 0) ? world.Map.GetTerrainIndex(cell) : ActorMapWorldExts.GetCustomMovementLayers(world)[cell.Layer].GetTerrainIndex(cell));
			short value = short.MaxValue;
			if (b != byte.MaxValue)
			{
				value = terrainInfos[b].Cost;
			}

			CellLayer<short> cellLayer = cellsCost[cell.Layer];
			cellLayer[cell] = value;
		}

		private void UpdateCellBlocking(CPos cell)
		{
			using (new PerfSample("locomotor_cache"))
			{
				if (Round8TryUpdateGroundBlocking(cell))
				{
					return;
				}

				using BlockingActorCursor blockingActorCursor = new BlockingActorCursor(actorMap, cell);
				CellLayer<CellCache> cellLayer = blockingCache[cell.Layer];
				CellFlag cellFlag = CellFlag.HasFreeSpace;
				if (!blockingActorCursor.MoveNext() || (sharesCell && actorMap.HasFreeSubCell(cell)))
				{
					cellLayer[cell] = new CellCache(default, cellFlag);
					return;
				}

				LongBitSet<PlayerBitMask> immovable = default;
				LongBitSet<PlayerBitMask> crushable = world.AllPlayersMask;
				bool flag = false;
				do
				{
					Actor current = blockingActorCursor.Current;
					Mobile mobile = current.OccupiesSpace as Mobile;
					bool flag2 = mobile != null && !mobile.IsTraitDisabled && !mobile.IsTraitPaused && !mobile.IsImmovable;
					bool flag3 = flag2 && mobile.CurrentMovementTypes.HasMovementType(MovementType.Horizontal);
					if (current.OccupiesSpace is Building building && building.TransitOnlyCells().Contains(cell))
					{
						cellFlag |= CellFlag.HasTransitOnlyActor;
						continue;
					}

					BlockingTraits blockingTraits = BlockingTraits.For(current);
					LongBitSet<PlayerBitMask> longBitSet = world.NoPlayersMask;
					if (blockingTraits.UsesNativeCrushables())
					{
						ICrushable[] crushable2 = blockingTraits.Crushable;
						if (crushable2.Length != 0)
						{
							cellFlag |= CellFlag.HasCrushableActor;
							if (!Info.Crushes.IsEmpty)
							{
								ICrushable[] array = crushable2;
								foreach (ICrushable crushable3 in array)
								{
									longBitSet = longBitSet.Union(crushable3.CrushableBy(current, Info.Crushes));
								}
							}
						}
					}
					else
					{
						foreach (ICrushable item in blockingTraits.Crushables(current))
						{
							cellFlag |= CellFlag.HasCrushableActor;
							longBitSet = longBitSet.Union(item.CrushableBy(current, Info.Crushes));
						}
					}

					cellFlag = (CellFlag)((uint)cellFlag | (uint)(flag3 ? 1 : 2));
					LongBitSet<PlayerBitMask> longBitSet2 = world.AllPlayersMask;
					if (flag2)
					{
						cellFlag |= CellFlag.HasMovableActor;
						longBitSet2 = longBitSet2.Except(current.Owner.AlliedPlayersMask);
					}

					if (world.RulesContainTemporaryBlocker && blockingTraits.HasTemporaryBlocker)
					{
						cellFlag |= CellFlag.HasTemporaryBlocker;
					}

					if (flag)
					{
						crushable = crushable.Intersect(longBitSet);
						immovable = immovable.Union(longBitSet2);
					}
					else
					{
						crushable = longBitSet;
						immovable = longBitSet2;
						flag = true;
					}
				}
				while (blockingActorCursor.MoveNext());
				cellLayer[cell] = new CellCache(immovable, cellFlag, crushable);
			}
		}

		private sealed class Round14_003C_003Ec__DisplayClass10_0
		{
			public Locomotor _003C_003E4__this;
			public Actor self;
			public Actor ignore;
			public CPos cell;
			public BlockedByActor check;
			internal bool _003CRound14GetCustomSubCell_003Eb__0(Actor other)
			{
				return _003C_003E4__this.Round14BlocksSubCell(self, other, ignore, cell, check);
			}
		}

		private byte[] round6DirtyGround;

		private int round6GroundWidth;

		private int round6GroundHeight;

		private int GroundCacheIndex(CPos cell)
		{
			if (cell.Layer != 0 || (uint)cell.X >= (uint)round6GroundWidth || (uint)cell.Y >= (uint)round6GroundHeight)
			{
				return -1;
			}

			return cell.Y * round6GroundWidth + cell.X;
		}

		private bool Round8TryUpdateGroundBlocking(CPos cell)
		{
			if (!(this.actorMap is ActorMap actorMap))
			{
				return false;
			}

			if (!actorMap.Round8TryReadGroundBlocker(cell, out var blocker))
			{
				return Round15TryUseCrowd(actorMap, cell);
			}

			if (blocker.Actor == null || (sharesCell && blocker.AllowsSharing))
			{
				blockingCache[0][cell] = new CellCache(default, CellFlag.HasFreeSpace);
				return true;
			}

			CellFlag cellFlag = (blocker.Moving ? CellFlag.HasMovingActor : CellFlag.HasStationaryActor);
			LongBitSet<PlayerBitMask> immovable = world.AllPlayersMask;
			if (blocker.CanMove)
			{
				cellFlag |= CellFlag.HasMovableActor;
				immovable = immovable.Except(blocker.Actor.Owner.AlliedPlayersMask);
			}

			LongBitSet<PlayerBitMask> crushable = world.NoPlayersMask;
			if (blocker.Crushables.Length != 0)
			{
				cellFlag |= CellFlag.HasCrushableActor;
				if (!Info.Crushes.IsEmpty)
				{
					ICrushable[] crushables = blocker.Crushables;
					foreach (ICrushable crushable2 in crushables)
					{
						crushable = crushable.Union(crushable2.CrushableBy(blocker.Actor, Info.Crushes));
					}
				}
			}

			blockingCache[0][cell] = new CellCache(immovable, cellFlag, crushable);
			return true;
		}

		internal bool Round14TryEmptyStep(CPos cell, SubCell preferred, out SubCell next)
		{
			next = SubCell.Invalid;
			if (!(this.actorMap is ActorMap actorMap) || !actorMap.Round14GroundVacant(cell) || MovementCostForCell(cell) == short.MaxValue)
			{
				return false;
			}

			next = (sharesCell ? ((preferred == SubCell.Any) ? world.Map.Grid.DefaultSubCell : preferred) : SubCell.FullCell);
			return true;
		}

		internal bool Round14BlocksSubCell(Actor mover, Actor other, Actor ignore, CPos cell, BlockedByActor check)
		{
			return IsBlockedBy(mover, other, ignore, cell, check, GetCache(cell).CellFlag);
		}

		private SubCell Round14GetCustomSubCell(Actor self, CPos cell, BlockedByActor check, SubCell preferred, Actor ignore)
		{
			Round14_003C_003Ec__DisplayClass10_0 CS_0024_003C_003E8__locals12 = new Round14_003C_003Ec__DisplayClass10_0();
			CS_0024_003C_003E8__locals12._003C_003E4__this = this;
			CS_0024_003C_003E8__locals12.self = self;
			CS_0024_003C_003E8__locals12.ignore = ignore;
			CS_0024_003C_003E8__locals12.cell = cell;
			CS_0024_003C_003E8__locals12.check = check;
			Func<Actor, bool> func = (Actor other) => CS_0024_003C_003E8__locals12._003C_003E4__this.Round14BlocksSubCell(CS_0024_003C_003E8__locals12.self, other, CS_0024_003C_003E8__locals12.ignore, CS_0024_003C_003E8__locals12.cell, CS_0024_003C_003E8__locals12.check);
			if (sharesCell)
			{
				return world.ActorMap.FreeSubCell(CS_0024_003C_003E8__locals12.cell, preferred, func);
			}

			if (!world.ActorMap.AnyActorsAt(CS_0024_003C_003E8__locals12.cell, SubCell.FullCell, func))
			{
				return SubCell.FullCell;
			}

			return SubCell.Invalid;
		}

		private bool Round15TryUseCrowd(ActorMap map, CPos cell)
		{
			if (!map.Round15TryReadCrowd(cell, world.ActorQueryVersion, out var crowd))
			{
				return false;
			}

			if (sharesCell && crowd.HasFreeSubCell)
			{
				blockingCache[0][cell] = new CellCache(default, CellFlag.HasFreeSpace);
				return true;
			}

			if ((!Info.Crushes.IsEmpty && (crowd.Flags & CellFlag.HasCrushableActor) != 0) || (crowd.AllMovable && crowd.MovableOwner == null))
			{
				return false;
			}

			LongBitSet<PlayerBitMask> immovable = world.AllPlayersMask;
			if (crowd.AllMovable)
			{
				immovable = immovable.Except(crowd.MovableOwner.AlliedPlayersMask);
			}

			blockingCache[0][cell] = new CellCache(immovable, crowd.Flags, world.NoPlayersMask);
			return true;
		}

		internal bool Round16CanSkipClosedCheck(CPos cell, BlockedByActor check)
		{
			if (check == BlockedByActor.None)
			{
				return true;
			}

			int num = GroundCacheIndex(cell);
			if (num < 0 || round6DirtyGround[num] != 0)
			{
				return false;
			}

			CellFlag cellFlag = blockingCache[0][cell].CellFlag;
			if ((cellFlag & (CellFlag.HasTemporaryBlocker | CellFlag.HasTransitOnlyActor)) != 0)
			{
				return false;
			}

			if (!Info.Crushes.IsEmpty)
			{
				return (cellFlag & CellFlag.HasCrushableActor) == 0;
			}

			return true;
		}
	}
}
