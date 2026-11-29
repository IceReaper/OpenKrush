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
using OpenRA.Mods.Common.Traits;
using OpenRA.Primitives;

namespace OpenRA.Mods.Common.Pathfinder
{
	/// <summary>
	/// A dense pathfinding graph that supports a search over all cells within a map.
	/// It implements the ability to cost and get connections for cells, and supports <see cref="ICustomMovementLayer"/>.
	/// </summary>
	sealed class PathGraph : IPathGraph
	{
		public const int PathCostForInvalidPath = int.MaxValue;
		public const short MovementCostForUnreachableCell = short.MaxValue;
		const int LaneBiasCost = 1;

		readonly ICustomMovementLayer[] customMovementLayers;
		readonly int customMovementLayersEnabledForLocomotor;
		readonly Locomotor locomotor;
		readonly Actor actor;
		readonly World world;
		readonly BlockedByActor check;
		readonly Func<CPos, int> customCost;
		readonly Actor ignoreActor;
		readonly bool inReverse;
		readonly bool laneBias;
		readonly bool checkTerrainHeight;
		readonly CellInfoLayerPool.PooledCellInfoLayer pooledLayer;
		readonly CellLayer<CellInfo>[] cellInfoForLayer;

		public PathGraph(CellInfoLayerPool layerPool, Locomotor locomotor, Actor actor, World world, BlockedByActor check, Func<CPos, int> customCost, Actor ignoreActor, bool inReverse, bool laneBias)
		{
			this.locomotor = locomotor;
			this.world = world;
			this.actor = actor;
			this.check = check;
			this.customCost = customCost;
			this.ignoreActor = ignoreActor;
			this.inReverse = inReverse;
			this.laneBias = laneBias;
			checkTerrainHeight = world.Map.Grid.MaximumTerrainHeight > 0;
			customMovementLayers = ActorMapWorldExts.GetCustomMovementLayers(world);
			if (customMovementLayers.Length == 1 && customMovementLayers[0] == null && world.Map.Grid.Type == MapGridType.Rectangular)
			{
				round16Buffer = layerPool.Round16Rent();
				if (round16Buffer != null)
				{
					round16Pool = layerPool;
					round16CheckClosedFirst = customCost == null && (check == BlockedByActor.None || (ignoreActor == null && world.ActorMap.GetType() == typeof(ActorMap)));
					return;
				}
			}

			ICustomMovementLayer[] array = customMovementLayers;
			foreach (ICustomMovementLayer customMovementLayer in array)
			{
				if (customMovementLayer != null && customMovementLayer.EnabledForLocomotor(locomotor.Info))
				{
					customMovementLayersEnabledForLocomotor++;
				}
			}

			pooledLayer = layerPool.Get();
			cellInfoForLayer = new CellLayer<CellInfo>[customMovementLayers.Length];
			cellInfoForLayer[0] = pooledLayer.GetLayer();
			array = customMovementLayers;
			foreach (ICustomMovementLayer customMovementLayer2 in array)
			{
				if (customMovementLayer2 != null && customMovementLayer2.EnabledForLocomotor(locomotor.Info))
				{
					cellInfoForLayer[customMovementLayer2.Index] = pooledLayer.GetLayer();
				}
			}
		}

		// Sets of neighbors for each incoming direction. These exclude the neighbors which are guaranteed
		// to be reached more cheaply by a path through our parent cell which does not include the current cell.
		// For horizontal/vertical directions, the set is the three cells 'ahead'. For diagonal directions, the set
		// is the three cells ahead, plus the two cells to the side. Effectively, these are the cells left over
		// if you ignore the ones reachable from the parent cell.
		// We can do this because for any cell in range of both the current and parent location,
		// if we can reach it from one we are guaranteed to be able to reach it from the other.
		static readonly CVec[][] DirectedNeighbors =
		{
			new[] { new CVec(-1, -1), new CVec(0, -1), new CVec(1, -1), new CVec(-1, 0), new CVec(-1, 1) }, // TL
			new[] { new CVec(-1, -1), new CVec(0, -1), new CVec(1, -1) }, // T
			new[] { new CVec(-1, -1), new CVec(0, -1), new CVec(1, -1), new CVec(1, 0), new CVec(1, 1) }, // TR
			new[] { new CVec(-1, -1), new CVec(-1, 0), new CVec(-1, 1) }, // L
			CVec.Directions,
			new[] { new CVec(1, -1), new CVec(1, 0), new CVec(1, 1) }, // R
			new[] { new CVec(-1, -1), new CVec(-1, 0), new CVec(-1, 1), new CVec(0, 1), new CVec(1, 1) }, // BL
			new[] { new CVec(-1, 1), new CVec(0, 1), new CVec(1, 1) }, // B
			new[] { new CVec(1, -1), new CVec(1, 0), new CVec(-1, 1), new CVec(0, 1), new CVec(1, 1) }, // BR
		};

		// With height discontinuities between the parent and current cell, we cannot optimize the possible neighbors.
		// It is no longer true that for any cell in range of both the current and parent location,
		// if we can reach it from one we are guaranteed to be able to reach it from the other.
		// This is because a height discontinuity may have prevented the parent location from reaching,
		// but our current cell on a new height may be able to reach as the height difference may be small enough.
		// Therefore, we can only exclude the parent cell in each set of directions.
		static readonly CVec[][] DirectedNeighborsConservative =
		{
			CVec.Directions.Exclude(new CVec(1, 1)).ToArray(), // TL
			CVec.Directions.Exclude(new CVec(0, 1)).ToArray(), // T
			CVec.Directions.Exclude(new CVec(-1, 1)).ToArray(), // TR
			CVec.Directions.Exclude(new CVec(1, 0)).ToArray(), // L
			CVec.Directions,
			CVec.Directions.Exclude(new CVec(-1, 0)).ToArray(), // R
			CVec.Directions.Exclude(new CVec(1, -1)).ToArray(), // BL
			CVec.Directions.Exclude(new CVec(0, -1)).ToArray(), // B
			CVec.Directions.Exclude(new CVec(-1, -1)).ToArray(), // BR
		};

		public List<GraphConnection> GetConnections(CPos position)
		{
			List<GraphConnection> result = new List<GraphConnection>();
			CollectConnections(position, result);
			return result;
		}

		bool CanEnterNode(CPos srcNode, CPos destNode)
		{
			return
				locomotor.MovementCostToEnterCell(actor, srcNode, destNode, check, ignoreActor)
				!= MovementCostForUnreachableCell;
		}

		int GetPathCostToNode(CPos srcNode, CPos destNode, CVec direction)
		{
			var movementCost = locomotor.MovementCostToEnterCell(actor, srcNode, destNode, check, ignoreActor);
			if (movementCost != MovementCostForUnreachableCell)
				return CalculateCellPathCost(destNode, direction, movementCost);

			return PathCostForInvalidPath;
		}

		int CalculateCellPathCost(CPos neighborCPos, CVec direction, short movementCost)
		{
			var cellCost = direction.X * direction.Y != 0
				? Exts.MultiplyBySqrtTwo(movementCost)
				: movementCost;

			if (customCost != null)
			{
				var customCellCost = customCost(neighborCPos);
				if (customCellCost == PathCostForInvalidPath)
					return PathCostForInvalidPath;

				cellCost += customCellCost;
			}

			// Directional bonuses for smoother flow!
			if (laneBias)
			{
				var ux = neighborCPos.X + (inReverse ? 1 : 0) & 1;
				var uy = neighborCPos.Y + (inReverse ? 1 : 0) & 1;

				if ((ux == 0 && direction.Y < 0) || (ux == 1 && direction.Y > 0))
					cellCost += LaneBiasCost;

				if ((uy == 0 && direction.X < 0) || (uy == 1 && direction.X > 0))
					cellCost += LaneBiasCost;
			}

			return cellCost;
		}

		public CellInfo this[CPos pos]
		{
			get
			{
				if (round16Buffer == null)
				{
					return cellInfoForLayer[pos.Layer][pos];
				}

				return round16Buffer.Get(pos);
			}

			set
			{
				if (round16Buffer == null)
				{
					cellInfoForLayer[pos.Layer][pos] = value;
					return;
				}

				round16Buffer.Set(pos, value);
				round19GraphWriteVersion++;
			}
		}

		public void Dispose()
		{
			Round16SearchBuffer round16SearchBuffer = round16Buffer;
			if (round16SearchBuffer != null)
			{
				round16Buffer = null;
				round16Pool.Round16Return(round16SearchBuffer);
			}
			else
			{
				pooledLayer?.Dispose();
			}
		}

		readonly struct Round19Neighbor
		{
			public readonly CPos Cell;
			public readonly int Cost;
			public readonly CellInfo PreviousInfo;

			public Round19Neighbor(CPos cell, int cost, CellInfo previousInfo)
			{
				Cell = cell;
				Cost = cost;
				PreviousInfo = previousInfo;
			}
		}

		private readonly CellInfoLayerPool round16Pool;

		private readonly bool round16CheckClosedFirst;

		private Round16SearchBuffer round16Buffer;

		private uint round19GraphWriteVersion;

		internal void CollectConnections(CPos position, List<GraphConnection> result)
		{
			byte layer = position.Layer;
			CPos previousNode = this[position].PreviousNode;
			int num = (position.Y - previousNode.Y) * 3 + position.X - previousNode.X + 4;
			CellLayer<byte> height = world.Map.Height;
			CVec[] array = ((checkTerrainHeight && layer == 0 && previousNode.Layer == 0 && height[position] != height[previousNode]) ? DirectedNeighborsConservative : DirectedNeighbors)[num];
			result.Clear();
			result.EnsureCapacity(array.Length + ((layer != 0) ? 1 : customMovementLayersEnabledForLocomotor));
			Round16SearchBuffer round16SearchBuffer = round16Buffer;
			CVec[] array2;
			if (round16SearchBuffer != null)
			{
				array2 = array;
				foreach (CVec cVec in array2)
				{
					CPos cPos = position + cVec;
					if (!round16CheckClosedFirst || !round16SearchBuffer.IsClosed(cPos) || !locomotor.Round16CanSkipClosedCheck(cPos, check))
					{
						int pathCostToNode = GetPathCostToNode(position, cPos, cVec);
						if (pathCostToNode != int.MaxValue && round16SearchBuffer.Get(cPos).Status != CellStatus.Closed)
						{
							result.Add(new GraphConnection(cPos, pathCostToNode));
						}
					}
				}

				return;
			}

			array2 = array;
			foreach (CVec cVec2 in array2)
			{
				CPos cPos2 = position + cVec2;
				int pathCostToNode2 = GetPathCostToNode(position, cPos2, cVec2);
				if (pathCostToNode2 != int.MaxValue && this[cPos2].Status != CellStatus.Closed)
				{
					result.Add(new GraphConnection(cPos2, pathCostToNode2));
				}
			}

			if (layer == 0)
			{
				ICustomMovementLayer[] array3 = customMovementLayers;
				foreach (ICustomMovementLayer customMovementLayer in array3)
				{
					if (customMovementLayer != null && customMovementLayer.EnabledForLocomotor(locomotor.Info))
					{
						CPos cPos3 = new CPos(position.X, position.Y, customMovementLayer.Index);
						short num2 = customMovementLayer.EntryMovementCost(locomotor.Info, cPos3);
						if (num2 != short.MaxValue && CanEnterNode(position, cPos3) && this[cPos3].Status != CellStatus.Closed)
						{
							result.Add(new GraphConnection(cPos3, num2));
						}
					}
				}
			}
			else
			{
				CPos cPos4 = new CPos(position.X, position.Y, 0);
				short num3 = customMovementLayers[layer].ExitMovementCost(locomotor.Info, cPos4);
				if (num3 != short.MaxValue && CanEnterNode(position, cPos4) && this[cPos4].Status != CellStatus.Closed)
				{
					result.Add(new GraphConnection(cPos4, num3));
				}
			}
		}

		internal bool Round19HasNativeBuffer() => round16Buffer != null;

		[System.Runtime.CompilerServices.SkipLocalsInit]
		internal CPos Round19Expand(IPriorityQueue<GraphConnection> queue, Func<CPos, int> heuristic, int weight)
		{
			var position = queue.Pop().Destination;
			var buffer = round16Buffer;
			var origin = buffer.Get(position);
			buffer.Set(position, new CellInfo(CellStatus.Closed, origin.CostSoFar, origin.EstimatedTotalCost, origin.PreviousNode));
			var previous = origin.PreviousNode;
			var directionIndex = (position.Y - previous.Y) * 3 + position.X - previous.X + 4;
			var height = world.Map.Height;
			var neighbors = (checkTerrainHeight && position.Layer == 0 && previous.Layer == 0 && height[position] != height[previous] ? DirectedNeighborsConservative : DirectedNeighbors)[directionIndex];
			Span<Round19Neighbor> candidates = stackalloc Round19Neighbor[neighbors.Length];
			var count = 0;
			var version = round19GraphWriteVersion;
			// Finish reading movement costs before invoking the heuristic, as on the general path.
			foreach (var direction in neighbors)
			{
				var next = position + direction;
				if (round16CheckClosedFirst && buffer.IsClosed(next) && locomotor.Round16CanSkipClosedCheck(next, check))
					continue;
				var cost = GetPathCostToNode(position, next, direction);
				if (cost == int.MaxValue)
					continue;
				var info = buffer.Get(next);
				if (info.Status != CellStatus.Closed)
					candidates[count++] = new Round19Neighbor(next, cost, info);
			}

			for (var i = 0; i < count; i++)
			{
				ref readonly var candidate = ref candidates[i];
				var next = candidate.Cell;
				var info = version == round19GraphWriteVersion && buffer == round16Buffer ? candidate.PreviousInfo : this[next];
				var cost = origin.CostSoFar + candidate.Cost;
				var open = info.Status == CellStatus.Open;
				if (info.Status == CellStatus.Closed || (open && cost >= info.CostSoFar))
					continue;
				var estimate = open ? info.EstimatedTotalCost - info.CostSoFar : heuristic(next) * weight / 100;
				var total = cost + estimate;
				var updated = new CellInfo(CellStatus.Open, cost, total, position);
				if (buffer == round16Buffer)
					buffer.Set(next, updated);
				else
					this[next] = updated;
				if (!open)
					queue.Add(new GraphConnection(next, total));
			}

			return position;
		}
	}
}
