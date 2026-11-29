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
using OpenRA.Activities;
using OpenRA.Mods.Common.Pathfinder;
using OpenRA.Mods.Common.Traits;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.Common.Activities
{
	public class Move : Activity
	{
		readonly Mobile mobile;
		readonly WDist nearEnough;
		readonly Func<BlockedByActor, List<CPos>> getPath;
		readonly Actor ignoreActor;
		readonly Color? targetLineColor;

		static readonly BlockedByActor[] PathSearchOrder =
		{
			BlockedByActor.All,
			BlockedByActor.Stationary,
			BlockedByActor.Immovable,
			BlockedByActor.None
		};

		int carryoverProgress;
		int lastMovePartCompletedTick;

		List<CPos> path;
		CPos? destination;

		// For dealing with blockers
		bool hasWaited;
		int waitTicksRemaining;

		// To work around queued activity issues while minimizing changes to legacy behaviour
		readonly bool evaluateNearestMovableCell;

		// Scriptable move order
		// Ignores lane bias
		public Move(Actor self, CPos destination, Color? targetLineColor = null)
		{
			// PERF: Because we can be sure that OccupiesSpace is Mobile here, we can save some performance by avoiding querying for the trait.
			mobile = (Mobile)self.OccupiesSpace;

			getPath = check =>
			{
				using (var search = PathSearch.ToTargetCell(
					self.World, mobile.Locomotor, self, mobile.ToCell, destination, check, laneBias: false))
					return mobile.Pathfinder.FindPath(search);
			};

			this.destination = destination;
			this.targetLineColor = targetLineColor;
			nearEnough = WDist.Zero;
		}

		public Move(Actor self, CPos destination, WDist nearEnough, Actor ignoreActor = null, bool evaluateNearestMovableCell = false,
			Color? targetLineColor = null)
		{
			// PERF: Because we can be sure that OccupiesSpace is Mobile here, we can save some performance by avoiding querying for the trait.
			mobile = (Mobile)self.OccupiesSpace;

			getPath = check =>
			{
				if (!this.destination.HasValue)
					return PathFinder.NoPath;

				return mobile.Pathfinder.FindUnitPath(mobile.ToCell, this.destination.Value, self, ignoreActor, check);
			};

			// Note: Will be recalculated from OnFirstRun if evaluateNearestMovableCell is true
			this.destination = destination;

			this.nearEnough = nearEnough;
			this.ignoreActor = ignoreActor;
			this.evaluateNearestMovableCell = evaluateNearestMovableCell;
			this.targetLineColor = targetLineColor;
		}

		public Move(Actor self, Func<BlockedByActor, List<CPos>> getPath, Color? targetLineColor = null)
		{
			// PERF: Because we can be sure that OccupiesSpace is Mobile here, we can save some performance by avoiding querying for the trait.
			mobile = (Mobile)self.OccupiesSpace;

			this.getPath = getPath;

			destination = null;
			nearEnough = WDist.Zero;
			this.targetLineColor = targetLineColor;
		}

		private List<CPos> EvalPath(BlockedByActor check)
		{
			List<CPos> list = getPath(check);
			if (list == null)
			{
				throw new ArgumentNullException("source");
			}

			int i;
			for (i = 0; i < list.Count && list[i] != mobile.ToCell; i++)
			{
			}

			List<CPos> list2 = new List<CPos>(i);
			for (int j = 0; j < i; j++)
			{
				list2.Add(list[j]);
			}

			return list2;
		}

		protected override void OnFirstRun(Actor self)
		{
			if (evaluateNearestMovableCell && destination.HasValue)
			{
				var movableDestination = mobile.NearestMoveableCell(destination.Value);
				destination = mobile.CanEnterCell(movableDestination, check: BlockedByActor.Immovable) ? movableDestination : (CPos?)null;
			}

			// TODO: Change this to BlockedByActor.Stationary after improving the local avoidance behaviour
			foreach (var check in PathSearchOrder)
			{
				path = EvalPath(check);
				if (path.Count > 0)
					return;
			}
		}

		public override bool Tick(Actor self)
		{
			mobile.TurnToMove = false;
			if (IsCanceling && mobile.CanStayInCell(mobile.ToCell))
			{
				path?.Clear();
				return true;
			}

			if (mobile.IsTraitDisabled || mobile.IsTraitPaused)
			{
				return false;
			}

			if (destination == mobile.ToCell)
			{
				return true;
			}

			if (path.Count == 0)
			{
				destination = mobile.ToCell;
				return false;
			}

			destination = path[0];
			(CPos, SubCell)? tuple = PopPath(self);
			if (!tuple.HasValue)
			{
				return false;
			}

			WAngle wAngle = self.World.Map.FacingBetween(mobile.FromCell, tuple.Value.Item1, mobile.Facing);
			if (wAngle != mobile.Facing)
			{
				path.Add(tuple.Value.Item1);
				QueueChild(new Turn(self, wAngle));
				mobile.TurnToMove = true;
				return false;
			}

			mobile.SetLocation(mobile.FromCell, mobile.FromSubCell, tuple.Value.Item1, tuple.Value.Item2);
			Map map = self.World.Map;
			WPos wPos = ((mobile.FromCell.Layer == 0) ? map.CenterOfCell(mobile.FromCell) : ActorMapWorldExts.GetCustomMovementLayers(self.World)[mobile.FromCell.Layer].CenterOfCell(mobile.FromCell)) + map.Grid.OffsetOfSubCell(mobile.FromSubCell);
			WPos to = Util.BetweenCells(self.World, mobile.FromCell, mobile.ToCell) + (map.Grid.OffsetOfSubCell(mobile.FromSubCell) + map.Grid.OffsetOfSubCell(mobile.ToSubCell)) / 2;
			WRot? toTerrainOrientation = null;
			int length = mobile.Info.TerrainOrientationAdjustmentMargin.Length;
			if (length >= 0)
			{
				toTerrainOrientation = WRot.SLerp(map.TerrainOrientation(mobile.FromCell), map.TerrainOrientation(mobile.ToCell), 1, 2);
			}

			QueueChild(Round17RentFirst(this, wPos, to, mobile.Facing, mobile.Facing, null, toTerrainOrientation, length, carryoverProgress));
			carryoverProgress = 0;
			return false;
		}

		private (CPos Cell, SubCell SubCell)? PopPath(Actor self)
		{
			if (path.Count == 0)
			{
				return null;
			}

			CPos cPos = path[path.Count - 1];
			if (!Util.AreAdjacentCells(mobile.ToCell, cPos))
			{
				path = EvalPath(BlockedByActor.Immovable);
				return null;
			}

			bool flag = self.World.ContainsTemporaryBlocker(cPos, self);
			Locomotor locomotor = mobile.Locomotor;
			if (!flag && mobile.GetType() == typeof(Mobile) && mobile.Info.Round14UsesLocomotor(locomotor) && locomotor.Round14TryEmptyStep(cPos, mobile.FromSubCell, out var next))
			{
				hasWaited = false;
				path.RemoveAt(path.Count - 1);
				return (cPos, next);
			}

			if (!flag && mobile.CanEnterCell(cPos, ignoreActor))
			{
				hasWaited = false;
				path.RemoveAt(path.Count - 1);
				return (cPos, mobile.GetAvailableSubCell(cPos, mobile.FromSubCell, ignoreActor));
			}

			int num = nearEnough.Length / 1024;
			if (!flag && (mobile.ToCell - destination.Value).LengthSquared <= num * num && mobile.CanStayInCell(mobile.ToCell) && (path.Count < 2 || !Round14HasCloserCell(self, cPos)))
			{
				path.Clear();
				return null;
			}

			if (!mobile.CanEnterCell(cPos, ignoreActor, BlockedByActor.Immovable))
			{
				path = EvalPath(BlockedByActor.Immovable);
				return null;
			}

			ActorExts.NotifyBlocker(self, cPos);
			if (!hasWaited)
			{
				waitTicksRemaining = mobile.Info.LocomotorInfo.WaitAverage;
				hasWaited = true;
				return null;
			}

			if (--waitTicksRemaining >= 0)
			{
				return null;
			}

			hasWaited = false;
			if (CellIsEvacuating(self, cPos))
			{
				return null;
			}

			mobile.RemoveInfluence();
			List<CPos> list = EvalPath(BlockedByActor.All);
			mobile.AddInfluence();
			if (list.Count != 0)
			{
				path = list;
				CPos item = path[path.Count - 1];
				path.RemoveAt(path.Count - 1);
				return (item, mobile.GetAvailableSubCell(cPos, mobile.FromSubCell, ignoreActor));
			}

			if (mobile.IsBlocking)
			{
				CPos? adjacentCell = mobile.GetAdjacentCell(cPos);
				if (adjacentCell.HasValue)
				{
					CPos valueOrDefault = adjacentCell.GetValueOrDefault();
					if ((cPos - valueOrDefault).LengthSquared > 2)
					{
						path.Add(mobile.ToCell);
					}

					return (valueOrDefault, mobile.GetAvailableSubCell(valueOrDefault, mobile.FromSubCell, ignoreActor));
				}
			}

			return null;
		}

		protected override void OnLastRun(Actor self)
		{
			path = null;
		}

		bool CellIsEvacuating(Actor self, CPos cell)
		{
			foreach (var actor in self.World.ActorMap.GetActorsAt(cell))
			{
				var move = actor.OccupiesSpace as Mobile;
				if (move == null || !move.IsTraitEnabled() || !move.IsLeaving())
					return false;
			}

			return true;
		}

		public override void Cancel(Actor self, bool keepQueue = false)
		{
			Cancel(self, keepQueue, false);
		}

		public void Cancel(Actor self, bool keepQueue, bool forceClearPath)
		{
			// We need to clear the path here in order to prevent MovePart queueing new instances of itself
			// when the unit is making a turn.
			if (path != null && (forceClearPath || mobile.CanStayInCell(mobile.ToCell)))
				path.Clear();

			base.Cancel(self, keepQueue);
		}

		public override IEnumerable<Target> GetTargets(Actor self)
		{
			if (path != null)
				return Enumerable.Reverse(path).Select(c => Target.FromCell(self.World, c));
			if (destination != null)
				return new Target[] { Target.FromCell(self.World, destination.Value) };
			return Target.None;
		}

		public override IEnumerable<TargetLineNode> TargetLineNodes(Actor self)
		{
			// destination might be initialized with null, but will be set in a subsequent tick
			if (targetLineColor != null && destination != null)
				yield return new TargetLineNode(Target.FromCell(self.World, destination.Value), targetLineColor.Value);
		}

		abstract class MovePart : Activity
		{
			protected readonly Move Move;
			protected WPos From;
			protected WPos To;
			protected WAngle FromFacing;
			protected WAngle ToFacing;
			protected WRot? FromTerrainOrientation;
			protected WRot? ToTerrainOrientation;
			protected bool EnableArc;
			protected WPos ArcCenter;
			protected int ArcFromLength;
			protected WAngle ArcFromAngle;
			protected int ArcToLength;
			protected WAngle ArcToAngle;
			protected int Distance;
			private int terrainOrientationMargin;
			protected int progress;

			public MovePart(Move move, WPos from, WPos to, WAngle fromFacing, WAngle toFacing, WRot? fromTerrainOrientation, WRot? toTerrainOrientation, int terrainOrientationMargin, int carryoverProgress)
			{
				Move = move;
				IsInterruptible = false;
				Round17Configure(from, to, fromFacing, toFacing, fromTerrainOrientation, toTerrainOrientation, terrainOrientationMargin, carryoverProgress);
			}

			public override bool Tick(Actor self)
			{
				var mobile = Move.mobile;

				// Only move by a full speed step if we didn't already move this tick.
				// If we did, we limit the move to any carried-over leftover progress.
				if (Move.lastMovePartCompletedTick < self.World.WorldTick)
					progress += mobile.MovementSpeedForCell(self, mobile.ToCell);

				if (progress >= Distance)
				{
					mobile.SetCenterPosition(self, To);
					mobile.Facing = ToFacing;

					Move.lastMovePartCompletedTick = self.World.WorldTick;
					Queue(OnComplete(self, mobile, Move));
					return true;
				}

				WPos pos;
				if (EnableArc)
				{
					var angle = WAngle.Lerp(ArcFromAngle, ArcToAngle, progress, Distance);
					var length = int2.Lerp(ArcFromLength, ArcToLength, progress, Distance);
					var height = int2.Lerp(From.Z, To.Z, progress, Distance);
					pos = ArcCenter + new WVec(0, length, height).Rotate(WRot.FromYaw(angle));
				}
				else
					pos = WPos.Lerp(From, To, progress, Distance);

				if (self.Location.Layer == 0)
					pos -= new WVec(WDist.Zero, WDist.Zero, self.World.Map.DistanceAboveTerrain(pos));

				mobile.SetCenterPosition(self, pos);

				// Smoothly interpolate over terrain orientation changes
				if (FromTerrainOrientation.HasValue && progress < terrainOrientationMargin)
				{
					var currentCellOrientation = self.World.Map.TerrainOrientation(mobile.FromCell);
					var orientation = WRot.SLerp(FromTerrainOrientation.Value, currentCellOrientation, progress, terrainOrientationMargin);
					mobile.SetTerrainRampOrientation(self, orientation);
				}
				else if (ToTerrainOrientation.HasValue && Distance - progress < terrainOrientationMargin)
				{
					var currentCellOrientation = self.World.Map.TerrainOrientation(mobile.FromCell);
					var orientation = WRot.SLerp(ToTerrainOrientation.Value, currentCellOrientation, Distance - progress, terrainOrientationMargin);
					mobile.SetTerrainRampOrientation(self, orientation);
				}

				mobile.Facing = WAngle.Lerp(FromFacing, ToFacing, progress, Distance);
				return false;
			}

			protected abstract MovePart OnComplete(Actor self, Mobile mobile, Move parent);

			public override IEnumerable<Target> GetTargets(Actor self)
			{
				return Move.GetTargets(self);
			}

			public void Round17Reuse(WPos from, WPos to, WAngle fromFacing, WAngle toFacing, WRot? fromTerrainOrientation, WRot? toTerrainOrientation, int orientationMargin, int carryover)
			{
				Round17ReuseAsQueuedChild();
				Round17Configure(from, to, fromFacing, toFacing, fromTerrainOrientation, toTerrainOrientation, orientationMargin, carryover);
			}

			private void Round17Configure(WPos from, WPos to, WAngle fromFacing, WAngle toFacing, WRot? fromTerrainOrientation, WRot? toTerrainOrientation, int orientationMargin, int carryover)
			{
				From = from;
				To = to;
				FromFacing = fromFacing;
				ToFacing = toFacing;
				FromTerrainOrientation = fromTerrainOrientation;
				ToTerrainOrientation = toTerrainOrientation;
				progress = carryover;
				Distance = (to - from).Length;
				terrainOrientationMargin = Math.Min(orientationMargin, Distance / 2);
				EnableArc = false;
				int angle = (fromFacing - toFacing).Angle;
				if (angle != 0 && angle != 512)
				{
					WVec wVec = new WVec(1024, 0, 0).Rotate(WRot.FromYaw(fromFacing));
					WVec wVec2 = new WVec(1024, 0, 0).Rotate(WRot.FromYaw(toFacing));
					int num = wVec2.X * wVec.Y - wVec2.Y * wVec.X;
					if (num != 0)
					{
						WVec wVec3 = from - to;
						int num2 = (wVec2.Y * wVec3.X - wVec2.X * wVec3.Y) * 1024 / num;
						ArcCenter = new WPos(from.X + num2 * wVec.X / 1024, from.Y + num2 * wVec.Y / 1024, 0);
						ArcFromLength = (ArcCenter - from).HorizontalLength;
						ArcFromAngle = (ArcCenter - from).Yaw;
						ArcToLength = (ArcCenter - to).HorizontalLength;
						ArcToAngle = (ArcCenter - to).Yaw;
						EnableArc = true;
					}
				}
			}
		}

		class MoveFirstHalf : MovePart
		{
			public MoveFirstHalf(Move move, WPos from, WPos to, WAngle fromFacing, WAngle toFacing,
				WRot? fromTerrainOrientation, WRot? toTerrainOrientation, int terrainOrientationMargin, int carryoverProgress)
				: base(move, from, to, fromFacing, toFacing, fromTerrainOrientation, toTerrainOrientation, terrainOrientationMargin, carryoverProgress) { }

			static bool IsTurn(Mobile mobile, CPos nextCell, Map map)
			{
				// Some actors with a limited number of sprite facings should never move along curved trajectories.
				if (mobile.Info.AlwaysTurnInPlace)
					return false;

				// Tight U-turns should be done in place instead of making silly looking loops.
				var nextFacing = map.FacingBetween(nextCell, mobile.ToCell, mobile.Facing);
				var currentFacing = map.FacingBetween(mobile.ToCell, mobile.FromCell, mobile.Facing);
				var delta = (nextFacing - currentFacing).Angle;
				return delta != 0 && (delta < 384 || delta > 640);
			}

			protected override MovePart OnComplete(Actor self, Mobile mobile, Move parent)
			{
				Map map = self.World.Map;
				WVec a = map.Grid.OffsetOfSubCell(mobile.FromSubCell);
				WVec b = map.Grid.OffsetOfSubCell(mobile.ToSubCell);
				(CPos, SubCell)? tuple = parent.PopPath(self);
				if (tuple.HasValue)
				{
					if (!mobile.IsTraitPaused && !mobile.IsTraitDisabled && IsTurn(mobile, tuple.Value.Item1, map))
					{
						WVec b2 = map.Grid.OffsetOfSubCell(tuple.Value.Item2);
						WRot? toTerrainOrientation = null;
						int length = mobile.Info.TerrainOrientationAdjustmentMargin.Length;
						if (length >= 0)
						{
							toTerrainOrientation = WRot.SLerp(map.TerrainOrientation(mobile.ToCell), map.TerrainOrientation(tuple.Value.Item1), 1, 2);
						}

						MoveFirstHalf result = Round17StartArc(Move, Util.BetweenCells(self.World, mobile.FromCell, mobile.ToCell) + (a + b) / 2, Util.BetweenCells(self.World, mobile.ToCell, tuple.Value.Item1) + (b + b2) / 2, mobile.Facing, map.FacingBetween(mobile.ToCell, tuple.Value.Item1, mobile.Facing), ToTerrainOrientation, toTerrainOrientation, length, progress - Distance);
						mobile.FinishedMoving(self);
						mobile.SetLocation(mobile.ToCell, mobile.ToSubCell, tuple.Value.Item1, tuple.Value.Item2);
						return result;
					}

					parent.path.Add(tuple.Value.Item1);
				}

				WPos a2 = ((mobile.ToCell.Layer == 0) ? map.CenterOfCell(mobile.ToCell) : ActorMapWorldExts.GetCustomMovementLayers(self.World)[mobile.ToCell.Layer].CenterOfCell(mobile.ToCell));
				MoveSecondHalf result2 = Round17RentSecond(Move, Util.BetweenCells(self.World, mobile.FromCell, mobile.ToCell) + (a + b) / 2, a2 + b, mobile.Facing, mobile.Facing, ToTerrainOrientation, null, mobile.Info.TerrainOrientationAdjustmentMargin.Length, progress - Distance);
				mobile.EnteringCell(self);
				mobile.SetLocation(mobile.ToCell, mobile.ToSubCell, mobile.ToCell, mobile.ToSubCell);
				return result2;
			}
		}

		class MoveSecondHalf : MovePart
		{
			public MoveSecondHalf(Move move, WPos from, WPos to, WAngle fromFacing, WAngle toFacing,
				WRot? fromTerrainOrientation, WRot? toTerrainOrientation, int terrainOrientationMargin, int carryoverProgress)
				: base(move, from, to, fromFacing, toFacing, fromTerrainOrientation, toTerrainOrientation, terrainOrientationMargin, carryoverProgress) { }

			protected override MovePart OnComplete(Actor self, Mobile mobile, Move parent)
			{
				mobile.SetPosition(self, mobile.ToCell);

				// Move might immediately queue a new MoveFirstHalf within the same tick if we haven't
				// reached the end of the requested path. Make sure that any leftover movement progress is
				// correctly carried over into this new activity to avoid a glitch in the apparent move speed.
				Move.carryoverProgress = progress - Distance;
				return null;
			}
		}

		private MoveFirstHalf round17First;

		private MoveSecondHalf round17Second;

		private bool Round14HasCloserCell(Actor self, CPos blocked)
		{
			int lengthSquared = (blocked - destination.Value).LengthSquared;
			CVec[] directions = CVec.Directions;
			foreach (CVec cVec in directions)
			{
				CPos cPos = blocked + cVec;
				if (cPos != self.Location && (cPos - destination.Value).LengthSquared <= lengthSquared && mobile.CanEnterCell(cPos, ignoreActor))
				{
					return true;
				}
			}

			return false;
		}

		private static MoveFirstHalf Round17RentFirst(Move move, WPos from, WPos to, WAngle fromFacing, WAngle toFacing, WRot? fromTerrainOrientation, WRot? toTerrainOrientation, int orientationMargin, int carryover)
		{
			if (move.GetType() != typeof(Move) || !move.Round17ChildChainDrained())
			{
				return new MoveFirstHalf(move, from, to, fromFacing, toFacing, fromTerrainOrientation, toTerrainOrientation, orientationMargin, carryover);
			}

			MoveFirstHalf moveFirstHalf = move.round17First;
			if (moveFirstHalf == null)
			{
				return move.round17First = new MoveFirstHalf(move, from, to, fromFacing, toFacing, fromTerrainOrientation, toTerrainOrientation, orientationMargin, carryover);
			}

			if (moveFirstHalf.State != ActivityState.Done)
			{
				return new MoveFirstHalf(move, from, to, fromFacing, toFacing, fromTerrainOrientation, toTerrainOrientation, orientationMargin, carryover);
			}

			moveFirstHalf.Round17Reuse(from, to, fromFacing, toFacing, fromTerrainOrientation, toTerrainOrientation, orientationMargin, carryover);
			return moveFirstHalf;
		}

		private static MoveSecondHalf Round17RentSecond(Move move, WPos from, WPos to, WAngle fromFacing, WAngle toFacing, WRot? fromTerrainOrientation, WRot? toTerrainOrientation, int orientationMargin, int carryover)
		{
			if (move.GetType() != typeof(Move))
			{
				return new MoveSecondHalf(move, from, to, fromFacing, toFacing, fromTerrainOrientation, toTerrainOrientation, orientationMargin, carryover);
			}

			MoveSecondHalf moveSecondHalf = move.round17Second;
			if (moveSecondHalf == null)
			{
				return move.round17Second = new MoveSecondHalf(move, from, to, fromFacing, toFacing, fromTerrainOrientation, toTerrainOrientation, orientationMargin, carryover);
			}

			if (moveSecondHalf.State != ActivityState.Done)
			{
				return new MoveSecondHalf(move, from, to, fromFacing, toFacing, fromTerrainOrientation, toTerrainOrientation, orientationMargin, carryover);
			}

			moveSecondHalf.Round17Reuse(from, to, fromFacing, toFacing, fromTerrainOrientation, toTerrainOrientation, orientationMargin, carryover);
			return moveSecondHalf;
		}

		private static MoveFirstHalf Round17StartArc(Move move, WPos from, WPos to, WAngle fromFacing, WAngle toFacing, WRot? fromTerrainOrientation, WRot? toTerrainOrientation, int orientationMargin, int carryover)
		{
			move.round17First = null;
			return new MoveFirstHalf(move, from, to, fromFacing, toFacing, fromTerrainOrientation, toTerrainOrientation, orientationMargin, carryover);
		}
	}
}
