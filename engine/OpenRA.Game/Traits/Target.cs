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
using System.Collections.ObjectModel;

namespace OpenRA.Traits
{
	public enum TargetType : byte { Invalid, Actor, Terrain, FrozenActor }
	public readonly struct Target
	{
		public static readonly Target[] None = Array.Empty<Target>();
		public static readonly Target Invalid = default(Target);

		readonly TargetType type;
		readonly Actor actor;
		readonly FrozenActor frozen;
		readonly WPos terrainCenterPosition;
		private readonly IReadOnlyList<WPos> terrainPositions;
		readonly CPos? cell;
		readonly SubCell? subCell;
		readonly int generation;

		Target(WPos terrainCenterPosition, WPos[] terrainPositions = null)
		{
			type = TargetType.Terrain;
			this.terrainCenterPosition = terrainCenterPosition;
			this.terrainPositions = terrainPositions ?? new[] { terrainCenterPosition };

			actor = null;
			frozen = null;
			cell = null;
			subCell = null;
			generation = 0;
		}

		Target(World w, CPos c, SubCell subCell)
		{
			type = TargetType.Terrain;
			terrainCenterPosition = w.Map.CenterOfSubCell(c, subCell);
			terrainPositions = new[] { terrainCenterPosition };
			cell = c;
			this.subCell = subCell;

			actor = null;
			frozen = null;
			generation = 0;
		}

		Target(Actor a)
		{
			type = TargetType.Actor;
			actor = a;
			generation = a.Generation;

			terrainCenterPosition = WPos.Zero;
			terrainPositions = null;
			frozen = null;
			cell = null;
			subCell = null;
		}

		Target(FrozenActor fa)
		{
			type = TargetType.FrozenActor;
			frozen = fa;

			terrainCenterPosition = WPos.Zero;
			terrainPositions = null;
			actor = null;
			cell = null;
			subCell = null;
			generation = 0;
		}

		public static Target FromPos(WPos p) { return new Target(p); }
		public static Target FromTargetPositions(in Target t)
		{
			WPos centerPosition = t.CenterPosition;
			TargetType targetType = t.Type;
			if (targetType == TargetType.Actor && t.actor.Round18ShareTargetPositions(centerPosition, out var snapshot))
			{
				return new Target(centerPosition, snapshot);
			}

			if (targetType == TargetType.FrozenActor)
			{
				ReadOnlyCollection<WPos> readOnlyCollection = t.frozen.Round18ReadSharedPositions();
				if (readOnlyCollection != null)
				{
					return new Target(centerPosition, readOnlyCollection);
				}
			}

			return new Target(centerPosition, t.Positions.ToArray());
		}
		public static Target FromCell(World w, CPos c, SubCell subCell = SubCell.FullCell) { return new Target(w, c, subCell); }
		public static Target FromActor(Actor a) { return a != null ? new Target(a) : Invalid; }
		public static Target FromFrozenActor(FrozenActor fa) { return new Target(fa); }

		public Actor Actor => actor;
		public FrozenActor FrozenActor => frozen;

		public TargetType Type
		{
			get
			{
				if (type == TargetType.Actor)
				{
					// Actor is no longer in the world
					if (!actor.IsInWorld || actor.IsDead)
						return TargetType.Invalid;

					// Actor generation has changed (teleported or captured)
					if (actor.Generation != generation)
						return TargetType.Invalid;
				}

				return type;
			}
		}

		public bool IsValidFor(Actor targeter)
		{
			if (targeter == null)
				return false;

			switch (Type)
			{
				case TargetType.Actor:
					return actor.IsTargetableBy(targeter);
				case TargetType.FrozenActor:
					return frozen.IsValid && frozen.Visible && !frozen.Hidden;
				case TargetType.Invalid:
					return false;
				default:
				case TargetType.Terrain:
					return true;
			}
		}

		// Currently all or nothing.
		// TODO: either replace based on target type or put in singleton trait
		public bool RequiresForceFire
		{
			get
			{
				if (actor == null)
					return false;

				// PERF: Avoid LINQ.
				var isTargetable = false;
				foreach (var targetable in actor.Targetables)
				{
					if (!targetable.IsTraitEnabled())
						continue;

					isTargetable = true;
					if (!targetable.RequiresForceFire)
						return false;
				}

				return isTargetable;
			}
		}

		// Representative position - see Positions for the full set of targetable positions.
		public WPos CenterPosition
		{
			get
			{
				switch (Type)
				{
					case TargetType.Actor:
						return actor.CenterPosition;
					case TargetType.FrozenActor:
						return frozen.CenterPosition;
					case TargetType.Terrain:
						return terrainCenterPosition;
					default:
					case TargetType.Invalid:
						throw new InvalidOperationException("Attempting to query the position of an invalid Target");
				}
			}
		}

		// Positions available to target for range checks
		static readonly WPos[] NoPositions = Array.Empty<WPos>();
		public IEnumerable<WPos> Positions
		{
			get
			{
				switch (Type)
				{
					case TargetType.Actor:
						return actor.GetTargetablePositions();
					case TargetType.FrozenActor:
						// TargetablePositions may be null if it is Invalid
						return frozen.TargetablePositions ?? NoPositions;
					case TargetType.Terrain:
						return terrainPositions;
					default:
					case TargetType.Invalid:
						return NoPositions;
				}
			}
		}

		public bool IsInRange(WPos origin, WDist range)
		{
			using TargetPositionCursor targetPositionCursor = Round11Positions();
			long lengthSquared = range.LengthSquared;
			while (targetPositionCursor.MoveNext())
			{
				if ((targetPositionCursor.Current - origin).HorizontalLengthSquared <= lengthSquared)
				{
					return true;
				}
			}

			return false;
		}

		public override string ToString()
		{
			switch (Type)
			{
				case TargetType.Actor:
					return actor.ToString();

				case TargetType.FrozenActor:
					return frozen.ToString();

				case TargetType.Terrain:
					return terrainCenterPosition.ToString();

				default:
				case TargetType.Invalid:
					return "Invalid";
			}
		}

		// Expose internal state for serialization by the orders code *only*
		internal TargetType SerializableType => type;
		internal Actor SerializableActor => actor;
		internal CPos? SerializableCell => cell;
		internal SubCell? SerializableSubCell => subCell;
		internal WPos SerializablePos => terrainCenterPosition;

		private TargetPositionCursor Round11Positions()
		{
			return Type switch
			{
				TargetType.Actor => actor.Round11TargetPositions(),
				TargetType.FrozenActor => new TargetPositionCursor(frozen.TargetablePositions),
				TargetType.Terrain => new TargetPositionCursor(terrainPositions),
				_ => default,
			};
		}

		public bool Round11IsInRangeBand(WPos origin, long inner, long outer)
		{
			using TargetPositionCursor targetPositionCursor = Round11Positions();
			bool flag = false;
			while (targetPositionCursor.MoveNext())
			{
				long horizontalLengthSquared = (targetPositionCursor.Current - origin).HorizontalLengthSquared;
				if (horizontalLengthSquared <= inner)
				{
					return false;
				}

				flag |= horizontalLengthSquared <= outer;
			}

			return flag;
		}

		public WPos Round11ClosestPositionTo(WPos origin)
		{
			using TargetPositionCursor targetPositionCursor = Round11Positions();
			if (!targetPositionCursor.MoveNext())
			{
				return default;
			}

			WPos a = targetPositionCursor.Current;
			long num = (a - origin).LengthSquared;
			while (targetPositionCursor.MoveNext())
			{
				long lengthSquared = (targetPositionCursor.Current - origin).LengthSquared;
				if (lengthSquared < num)
				{
					num = lengthSquared;
					a = targetPositionCursor.Current;
				}
			}

			return a;
		}

		private Target(WPos center, IReadOnlyList<WPos> positions)
		{
			this = default;
			type = TargetType.Terrain;
			terrainCenterPosition = center;
			terrainPositions = positions;
		}
	}
}
