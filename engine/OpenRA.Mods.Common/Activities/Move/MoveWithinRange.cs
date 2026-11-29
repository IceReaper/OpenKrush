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
using OpenRA.Mods.Common.Traits;
using OpenRA.Primitives;
using OpenRA.Traits;
using System;
using System.Collections;
using System.Runtime.InteropServices;
using OpenRA.Mods.Common.Performance;

namespace OpenRA.Mods.Common.Activities
{
	public class MoveWithinRange : MoveAdjacentTo
	{
		readonly WDist maxRange;
		readonly WDist minRange;
		readonly bool ignoreBlockers;
		readonly Map map;
		readonly int maxCells;
		readonly int minCells;

		public MoveWithinRange(Actor self, in Target target, WDist minRange, WDist maxRange, bool ignoreBlockers,
			WPos? initialTargetPosition = null, Color? targetLineColor = null)
			: base(self, target, initialTargetPosition, targetLineColor)
		{
			this.minRange = minRange;
			this.maxRange = maxRange;
			this.ignoreBlockers = ignoreBlockers;
			map = self.World.Map;
			maxCells = (maxRange.Length + 1023) / 1024;
			minCells = minRange.Length / 1024;
		}

		protected override bool ShouldStop(Actor self)
		{
			// We are now in range. Don't move any further!
			// HACK: This works around the pathfinder not returning the shortest path
			return AtCorrectRange(self.CenterPosition) && NotBlocked(self, self.CenterPosition) && Mobile.CanInteractWithGroundLayer(self) && Mobile.CanStayInCell(self.Location);
		}

		protected override bool ShouldRepath(Actor self, CPos targetLocation)
		{
			return lastVisibleTargetLocation != targetLocation && (!AtCorrectRange(self.CenterPosition) || !NotBlocked(self, self.CenterPosition)
				|| !Mobile.CanInteractWithGroundLayer(self) || !Mobile.CanStayInCell(self.Location));
		}

		protected override IEnumerable<CPos> CandidateMovementCells(Actor self)
		{
			return new Round10_003CCandidateMovementCells_003Ed__7(-2)
			{
				_003C_003E4__this = this,
				_003C_003E3__self = self
			};
		}

		bool AtCorrectRange(WPos origin)
		{
			return Target.IsInRange(origin, maxRange) && !Target.IsInRange(origin, minRange);
		}

		private bool NotBlocked(Actor self, WPos origin)
		{
			WPos hit;
			if (!ignoreBlockers)
			{
				return !ProjectileLinePerformance.InstantHitBlocking(self.World, self.Owner, origin, Target.CenterPosition, WDist.FromCells(1) / 2, out hit, self);
			}

			return true;
		}

		private sealed class Round10_003CCandidateMovementCells_003Ed__7 : IEnumerable<CPos>, IEnumerable, IEnumerator<CPos>, IDisposable, IEnumerator
		{
			private int _003C_003E1__state;
			private CPos _003C_003E2__current;
			private int _003C_003El__initialThreadId;
			public MoveWithinRange _003C_003E4__this;
			private Actor self;
			public Actor _003C_003E3__self;
			private long _003Cinner_003E5__2;
			private long _003Couter_003E5__3;
			private IEnumerator<CPos> _003C_003E7__wrap3;
			CPos IEnumerator<CPos>.Current => _003C_003E2__current;

			object IEnumerator.Current => _003C_003E2__current;

			public Round10_003CCandidateMovementCells_003Ed__7(int _003C_003E1__state)
			{
				this._003C_003E1__state = _003C_003E1__state;
				_003C_003El__initialThreadId = Environment.CurrentManagedThreadId;
			}

			void IDisposable.Dispose()
			{
				int num = _003C_003E1__state;
				if (num == -3 || num == 1)
				{
					try
					{
					}
					finally
					{
						_003C_003Em__Finally1();
					}
				}

				_003C_003E7__wrap3 = null;
				_003C_003E1__state = -2;
			}

			private bool MoveNext()
			{
				try
				{
					int num = _003C_003E1__state;
					MoveWithinRange moveWithinRange = _003C_003E4__this;
					switch (num)
					{
						default:
							return false;
						case 0:
							_003C_003E1__state = -1;
							_003Cinner_003E5__2 = moveWithinRange.minRange.LengthSquared;
							_003Couter_003E5__3 = moveWithinRange.maxRange.LengthSquared;
							_003C_003E7__wrap3 = moveWithinRange.map.FindTilesInAnnulus(moveWithinRange.lastVisibleTargetLocation, moveWithinRange.minCells, moveWithinRange.maxCells).GetEnumerator();
							_003C_003E1__state = -3;
							break;
						case 1:
							_003C_003E1__state = -3;
							break;
					}

					while (_003C_003E7__wrap3.MoveNext())
					{
						CPos current = _003C_003E7__wrap3.Current;
						if (moveWithinRange.Mobile.CanStayInCell(current))
						{
							WPos origin = moveWithinRange.map.CenterOfSubCell(current, moveWithinRange.Mobile.FromSubCell);
							Target target = moveWithinRange.Target;
							if (Round10InRangeBand(ref target, origin, _003Cinner_003E5__2, _003Couter_003E5__3) && moveWithinRange.NotBlocked(self, origin))
							{
								_003C_003E2__current = current;
								_003C_003E1__state = 1;
								return true;
							}
						}
					}

					_003C_003Em__Finally1();
					_003C_003E7__wrap3 = null;
					return false;
				}
				catch
				{
					//try-fault
					((IDisposable)this).Dispose();
					throw;
				}
			}

			bool IEnumerator.MoveNext()
			{
				//ILSpy generated this explicit interface implementation from .override directive in MoveNext
				return this.MoveNext();
			}

			private void _003C_003Em__Finally1()
			{
				_003C_003E1__state = -1;
				if (_003C_003E7__wrap3 != null)
				{
					_003C_003E7__wrap3.Dispose();
				}
			}

			void IEnumerator.Reset()
			{
				throw new NotSupportedException();
			}

			IEnumerator<CPos> IEnumerable<CPos>.GetEnumerator()
			{
				Round10_003CCandidateMovementCells_003Ed__7 obj;
				if (_003C_003E1__state == -2 && _003C_003El__initialThreadId == Environment.CurrentManagedThreadId)
				{
					_003C_003E1__state = 0;
					obj = this;
				}
				else
				{
					obj = new Round10_003CCandidateMovementCells_003Ed__7(0);
					obj._003C_003E4__this = _003C_003E4__this;
				}

				obj.self = _003C_003E3__self;
				return obj;
			}

			IEnumerator IEnumerable.GetEnumerator()
			{
				return ((IEnumerable<CPos>)this).GetEnumerator();
			}
		}

		private static bool Round10InRangeBand([In] ref Target target, WPos origin, long inner, long outer)
		{
			return target.Round11IsInRangeBand(origin, inner, outer);
		}
	}
}
