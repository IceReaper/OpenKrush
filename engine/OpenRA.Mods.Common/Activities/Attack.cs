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
using OpenRA.GameRules;
using OpenRA.Mods.Common.Traits;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Mods.Common.Performance;

namespace OpenRA.Mods.Common.Activities
{
	/* non-turreted attack */
	public class Attack : Activity, IActivityNotifyStanceChanged
	{
		[Flags]
		protected enum AttackStatus { UnableToAttack, NeedsToTurn, NeedsToMove, Attacking }

		readonly IEnumerable<AttackFrontal> attackTraits;
		readonly RevealsShroud[] revealsShroud;
		readonly IMove move;
		readonly IFacing facing;
		readonly IPositionable positionable;
		readonly bool forceAttack;
		readonly Color? targetLineColor;

		protected Target target;
		Target lastVisibleTarget;
		WDist lastVisibleMaximumRange;
		BitSet<TargetableType> lastVisibleTargetTypes;
		Player lastVisibleOwner;
		bool useLastVisibleTarget;
		bool wasMovingWithinRange;

		WDist minRange;
		WDist maxRange;
		AttackStatus attackStatus = AttackStatus.UnableToAttack;

		public Attack(Actor self, in Target target, bool allowMovement, bool forceAttack, Color? targetLineColor = null)
		{
			this.target = target;
			this.targetLineColor = targetLineColor;
			this.forceAttack = forceAttack;
			AttackFrontal[] array;
			AttackFrontal[] source = (array = self.TraitsImplementing<AttackFrontal>().ToArray());
			round16AttackTraits = array;
			attackTraits = source.Where(Exts.IsTraitEnabled);
			revealsShroud = self.TraitsImplementing<RevealsShroud>().ToArray();
			facing = self.Trait<IFacing>();
			positionable = self.Trait<IPositionable>();
			move = (allowMovement ? self.TraitOrDefault<IMove>() : null);
			if ((target.Type == TargetType.Actor && target.Actor.CanBeViewedByPlayer(self.Owner)) || target.Type == TargetType.FrozenActor || target.Type == TargetType.Terrain)
			{
				lastVisibleTarget = Target.FromPos(target.CenterPosition);
				Target rangeTarget = target;
				lastVisibleMaximumRange = attackTraits.Where((AttackFrontal x) => !x.IsTraitDisabled).Min((AttackFrontal x) => x.GetMaximumRangeVersusTarget(in rangeTarget));
				if (target.Type == TargetType.Actor)
				{
					lastVisibleOwner = target.Actor.Owner;
					lastVisibleTargetTypes = target.Actor.GetEnabledTargetTypes();
				}
				else if (target.Type == TargetType.FrozenActor)
				{
					lastVisibleOwner = target.FrozenActor.Owner;
					lastVisibleTargetTypes = target.FrozenActor.TargetTypes;
				}
			}
		}

		protected virtual Target RecalculateTarget(Actor self, out bool targetIsHiddenActor)
		{
			return TargetExtensions.Recalculate(target, self.Owner, out targetIsHiddenActor);
		}

		public override bool Tick(Actor self)
		{
			if (IsCanceling)
			{
				return true;
			}

			if (!Round16HasEnabledAttack())
			{
				Cancel(self);
				return false;
			}

			target = RecalculateTarget(self, out var targetIsHiddenActor);
			if (!targetIsHiddenActor && target.Type == TargetType.Actor)
			{
				lastVisibleTarget = Target.FromTargetPositions(in target);
				lastVisibleMaximumRange = Round16VisibleMaximumRange();
				lastVisibleOwner = target.Actor.Owner;
				lastVisibleTargetTypes = target.Actor.GetEnabledTargetTypes();
			}

			useLastVisibleTarget = targetIsHiddenActor || !target.IsValidFor(self);
			if ((wasMovingWithinRange & targetIsHiddenActor) || (useLastVisibleTarget && !lastVisibleTarget.IsValidFor(self)))
			{
				return true;
			}

			wasMovingWithinRange = false;
			WPos centerPosition = self.CenterPosition;
			if (useLastVisibleTarget)
			{
				if (lastVisibleTarget.IsInRange(centerPosition, lastVisibleMaximumRange) || move == null || lastVisibleMaximumRange == WDist.Zero)
				{
					return true;
				}

				wasMovingWithinRange = true;
				QueueChild(move.MoveWithinRange(in target, WDist.Zero, lastVisibleMaximumRange, ignoreBlockers: true, lastVisibleTarget.CenterPosition, Color.Red));
				return false;
			}

			this.attackStatus = AttackStatus.UnableToAttack;
			AttackFrontal[] array = round16AttackTraits;
			foreach (AttackFrontal attackFrontal in array)
			{
				if (attackFrontal.IsTraitEnabled())
				{
					AttackStatus attackStatus = TickAttack(self, attackFrontal);
					attackFrontal.IsAiming = attackStatus == AttackStatus.Attacking || attackStatus == AttackStatus.NeedsToTurn;
				}
			}

			if ((this.attackStatus & AttackStatus.NeedsToMove) != 0)
			{
				wasMovingWithinRange = true;
			}

			return this.attackStatus < AttackStatus.NeedsToTurn;
		}

		protected override void OnLastRun(Actor self)
		{
			AttackFrontal[] array = round16AttackTraits;
			foreach (AttackFrontal attackFrontal in array)
			{
				if (attackFrontal.IsTraitEnabled())
				{
					attackFrontal.IsAiming = false;
				}
			}
		}

		protected virtual AttackStatus TickAttack(Actor self, AttackFrontal attack)
		{
			if (!target.IsValidFor(self) || (attack.Info.AttackRequiresEnteringCell && !positionable.CanEnterCell(target.Actor.Location, null, BlockedByActor.None)))
			{
				return AttackStatus.UnableToAttack;
			}

			if (!attack.Info.TargetFrozenActors && !forceAttack && target.Type == TargetType.FrozenActor)
			{
				if (move == null)
				{
					return AttackStatus.UnableToAttack;
				}

				WDist range = revealsShroud.Where(Exts.IsTraitEnabled).MaxByOrDefault((RevealsShroud s) => s.Range)?.Range ?? WDist.FromCells(2);
				attackStatus |= AttackStatus.NeedsToMove;
				QueueChild(move.MoveWithinRange(in target, range, ignoreBlockers: true, target.CenterPosition, Color.Red));
				return AttackStatus.NeedsToMove;
			}

			bool flag = GetType() == typeof(Attack);
			List<Armament> list = (flag ? (round16Armaments ?? new List<Armament>()) : new List<Armament>());
			if (flag)
			{
				round16Armaments = null;
			}

			try
			{
				((AttackBase)attack).Round16AppendArmaments(target, forceAttack, list);
				if (list.Count == 0)
				{
					return AttackStatus.UnableToAttack;
				}

				return Round16AttackWith(self, attack, list);
			}
			finally
			{
				if (flag)
				{
					list.Clear();
					round16Armaments = list;
				}
			}
		}

		protected virtual void DoAttack(Actor self, AttackFrontal attack, IEnumerable<Armament> armaments)
		{
			if (attack.IsTraitPaused)
			{
				return;
			}

			if (armaments is List<Armament> list && list.GetType() == typeof(List<Armament>))
			{
				foreach (Armament item in list)
				{
					item.CheckFire(self, facing, in target);
				}

				return;
			}

			foreach (Armament armament in armaments)
			{
				armament.CheckFire(self, facing, in target);
			}
		}

		void IActivityNotifyStanceChanged.StanceChanged(Actor self, AutoTarget autoTarget, UnitStance oldStance, UnitStance newStance)
		{
			// Cancel non-forced targets when switching to a more restrictive stance if they are no longer valid for auto-targeting
			if (newStance > oldStance || forceAttack)
				return;

			// If lastVisibleTarget is invalid we could never view the target in the first place, so we just drop it here too
			if (!lastVisibleTarget.IsValidFor(self) || !autoTarget.HasValidTargetPriority(self, lastVisibleOwner, lastVisibleTargetTypes))
				target = Target.Invalid;
		}

		public override IEnumerable<TargetLineNode> TargetLineNodes(Actor self)
		{
			if (targetLineColor != null)
				yield return new TargetLineNode(useLastVisibleTarget ? lastVisibleTarget : target, targetLineColor.Value);
		}

		private readonly AttackFrontal[] round16AttackTraits;

		private List<Armament> round16Armaments;

		private bool Round16HasEnabledAttack()
		{
			AttackFrontal[] array = round16AttackTraits;
			for (int i = 0; i < array.Length; i++)
			{
				if (array[i].IsTraitEnabled())
				{
					return true;
				}
			}

			return false;
		}

		private WDist Round16VisibleMaximumRange()
		{
			bool flag = false;
			WDist wDist = WDist.MaxValue;
			AttackFrontal[] array = round16AttackTraits;
			foreach (AttackFrontal attackFrontal in array)
			{
				if (attackFrontal.IsTraitEnabled())
				{
					WDist maximumRangeVersusTarget = attackFrontal.GetMaximumRangeVersusTarget(in target);
					if (!flag || maximumRangeVersusTarget < wDist)
					{
						wDist = maximumRangeVersusTarget;
					}

					flag = true;
				}
			}

			if (!flag)
			{
				throw new InvalidOperationException("Sequence contains no elements");
			}

			return wDist;
		}

		private AttackStatus Round16AttackWith(Actor self, AttackFrontal attack, List<Armament> arms)
		{
			WDist wDist = arms[0].Weapon.MinRange;
			for (int i = 1; i < arms.Count; i++)
			{
				if (arms[i].Weapon.MinRange > wDist)
				{
					wDist = arms[i].Weapon.MinRange;
				}
			}

			minRange = wDist;
			WDist wDist2 = arms[0].MaxRange();
			for (int j = 1; j < arms.Count; j++)
			{
				WDist wDist3 = arms[j].MaxRange();
				if (wDist3 < wDist2)
				{
					wDist2 = wDist3;
				}
			}

			maxRange = wDist2;
			WPos b = self.CenterPosition;
			bool flag = false;
			foreach (Armament arm in arms)
			{
				if (!(arm.Weapon.Projectile is IBlockableProjectile blockableProjectile) || !blockableProjectile.IsBlockable())
				{
					flag = true;
					break;
				}
			}

			if (!this.target.IsInRange(b, maxRange) || (minRange.Length != 0 && this.target.IsInRange(b, minRange)) || (move is Mobile mobile && !mobile.CanInteractWithGroundLayer(self)) || (!flag && ProjectileLinePerformance.InstantHitBlocking(self.World, self.Owner, b, this.target.CenterPosition, WDist.FromCells(1) / 2, out var _, self)))
			{
				if (move == null)
				{
					return AttackStatus.UnableToAttack;
				}

				attackStatus |= AttackStatus.NeedsToMove;
				Target target = (useLastVisibleTarget ? lastVisibleTarget : this.target);
				QueueChild(move.MoveWithinRange(in this.target, minRange, maxRange, flag, target.CenterPosition, Color.Red));
				return AttackStatus.NeedsToMove;
			}

			if (!attack.TargetInFiringArc(self, in this.target, attack.Info.FacingTolerance))
			{
				WAngle yaw = (attack.GetTargetPosition(b, in this.target) - b).Yaw;
				facing.Facing = Util.TickFacing(facing.Facing, yaw, facing.TurnSpeed);
				if (!attack.TargetInFiringArc(self, in this.target, attack.Info.FacingTolerance))
				{
					attackStatus |= AttackStatus.NeedsToTurn;
					return AttackStatus.NeedsToTurn;
				}
			}

			attackStatus |= AttackStatus.Attacking;
			DoAttack(self, attack, arms);
			return AttackStatus.Attacking;
		}
	}
}
