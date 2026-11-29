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
using OpenRA.Primitives;
using OpenRA.Traits;
using System;
using OpenRA.Mods.Common.Performance;

namespace OpenRA.Mods.Common.Traits
{
	public enum UnitStance { HoldFire, ReturnFire, Defend, AttackAnything }

	[RequireExplicitImplementation]
	public interface IActivityNotifyStanceChanged : IActivityInterface
	{
		void StanceChanged(Actor self, AutoTarget autoTarget, UnitStance oldStance, UnitStance newStance);
	}

	[RequireExplicitImplementation]
	public interface INotifyStanceChanged
	{
		void StanceChanged(Actor self, AutoTarget autoTarget, UnitStance oldStance, UnitStance newStance);
	}

	[Desc("The actor will automatically engage the enemy when it is in range.")]
	public class AutoTargetInfo : ConditionalTraitInfo, Requires<AttackBaseInfo>, IEditorActorOptions
	{
		[Desc("It will try to hunt down the enemy if it is set to AttackAnything.")]
		public readonly bool AllowMovement = true;

		[Desc("It will try to pivot to face the enemy if stance is not HoldFire.")]
		public readonly bool AllowTurning = true;

		[Desc("Scan for new targets when idle.")]
		public readonly bool ScanOnIdle = true;

		[Desc("Set to a value >1 to override weapons maximum range for this.")]
		public readonly int ScanRadius = -1;

		[Desc("Possible values are HoldFire, ReturnFire, Defend and AttackAnything.",
			"Used for computer-controlled players, both Lua-scripted and regular Skirmish AI alike.")]
		public readonly UnitStance InitialStanceAI = UnitStance.AttackAnything;

		[Desc("Possible values are HoldFire, ReturnFire, Defend and AttackAnything. Used for human players.")]
		public readonly UnitStance InitialStance = UnitStance.Defend;

		[GrantedConditionReference]
		[Desc("The condition to grant to self while in the HoldFire stance.")]
		public readonly string HoldFireCondition = null;

		[GrantedConditionReference]
		[Desc("The condition to grant to self while in the ReturnFire stance.")]
		public readonly string ReturnFireCondition = null;

		[GrantedConditionReference]
		[Desc("The condition to grant to self while in the Defend stance.")]
		public readonly string DefendCondition = null;

		[GrantedConditionReference]
		[Desc("The condition to grant to self while in the AttackAnything stance.")]
		public readonly string AttackAnythingCondition = null;

		[FieldLoader.Ignore]
		public readonly Dictionary<UnitStance, string> ConditionByStance = new Dictionary<UnitStance, string>();

		[Desc("Allow the player to change the unit stance.")]
		public readonly bool EnableStances = true;

		[Desc("Ticks to wait until next AutoTarget: attempt.")]
		public readonly int MinimumScanTimeInterval = 3;

		[Desc("Ticks to wait until next AutoTarget: attempt.")]
		public readonly int MaximumScanTimeInterval = 8;

		[Desc("Display order for the stance dropdown in the map editor")]
		public readonly int EditorStanceDisplayOrder = 1;

		public override object Create(ActorInitializer init) { return new AutoTarget(init, this); }

		public override void RulesetLoaded(Ruleset rules, ActorInfo info)
		{
			base.RulesetLoaded(rules, info);

			if (HoldFireCondition != null)
				ConditionByStance[UnitStance.HoldFire] = HoldFireCondition;

			if (ReturnFireCondition != null)
				ConditionByStance[UnitStance.ReturnFire] = ReturnFireCondition;

			if (DefendCondition != null)
				ConditionByStance[UnitStance.Defend] = DefendCondition;

			if (AttackAnythingCondition != null)
				ConditionByStance[UnitStance.AttackAnything] = AttackAnythingCondition;
		}

		IEnumerable<EditorActorOption> IEditorActorOptions.ActorOptions(ActorInfo ai, World world)
		{
			// Indexed by UnitStance
			var stances = new[] { "holdfire", "returnfire", "defend", "attackanything" };

			var labels = new Dictionary<string, string>()
			{
				{ "holdfire", "Hold Fire" },
				{ "returnfire", "Return Fire" },
				{ "defend", "Defend" },
				{ "attackanything", "Attack Anything" },
			};

			yield return new EditorActorDropdown("Stance", EditorStanceDisplayOrder, labels,
				actor =>
				{
					var init = actor.GetInitOrDefault<StanceInit>(this);
					var stance = init?.Value ?? InitialStance;
					return stances[(int)stance];
				},
				(actor, value) => actor.ReplaceInit(new StanceInit(this, (UnitStance)stances.IndexOf(value))));
		}
	}

	public class AutoTarget : ConditionalTrait<AutoTargetInfo>, INotifyIdle, INotifyDamage, ITick, IResolveOrder, ISync, INotifyOwnerChanged
	{
		public readonly IEnumerable<AttackBase> ActiveAttackBases;

		readonly bool allowMovement;

		[Sync]
		int nextScanTime = 0;

		public UnitStance Stance => stance;

		[Sync]
		public Actor Aggressor;

		// NOT SYNCED: do not refer to this anywhere other than UI code
		public UnitStance PredictedStance;

		UnitStance stance;
		IDisableAutoTarget[] disableAutoTarget;
		INotifyStanceChanged[] notifyStanceChanged;
		IEnumerable<AutoTargetPriorityInfo> activeTargetPriorities;
		int conditionToken = Actor.InvalidConditionToken;

		public void SetStance(Actor self, UnitStance value)
		{
			if (stance == value)
				return;

			var oldStance = stance;
			stance = value;
			ApplyStanceCondition(self);

			foreach (var nsc in notifyStanceChanged)
				nsc.StanceChanged(self, this, oldStance, stance);

			if (self.CurrentActivity != null)
				foreach (var a in self.CurrentActivity.ActivitiesImplementing<IActivityNotifyStanceChanged>())
					a.StanceChanged(self, this, oldStance, stance);
		}

		void ApplyStanceCondition(Actor self)
		{
			if (conditionToken != Actor.InvalidConditionToken)
				conditionToken = self.RevokeCondition(conditionToken);

			if (Info.ConditionByStance.TryGetValue(stance, out var condition))
				conditionToken = self.GrantCondition(condition);
		}

		public AutoTarget(ActorInitializer init, AutoTargetInfo info) : base(info)
		{
			Actor self = init.Self;
			ActiveAttackBases = (round10AttackBases = self.TraitsImplementing<AttackBase>().ToArray()).Where(Exts.IsTraitEnabled);
			stance = init.GetValue<StanceInit, UnitStance>((self.Owner.IsBot || !self.Owner.Playable) ? info.InitialStanceAI : info.InitialStance);
			PredictedStance = stance;
			allowMovement = Info.AllowMovement && self.TraitOrDefault<IMove>() != null;
		}

		protected override void Created(Actor self)
		{
			activeTargetPriorities =
				from atp in (round10Priorities = (
					from ati in self.TraitsImplementing<AutoTargetPriority>()orderby ati.Info.Priority descending
					select ati).ToArray()).Where(Exts.IsTraitEnabled)select atp.Info;
			disableAutoTarget = self.TraitsImplementing<IDisableAutoTarget>().ToArray();
			notifyStanceChanged = self.TraitsImplementing<INotifyStanceChanged>().ToArray();
			ApplyStanceCondition(self);
			base.Created(self);
		}

		void INotifyOwnerChanged.OnOwnerChanged(Actor self, Player oldOwner, Player newOwner)
		{
			PredictedStance = self.Owner.IsBot || !self.Owner.Playable ? Info.InitialStanceAI : Info.InitialStance;
			SetStance(self, PredictedStance);
		}

		void IResolveOrder.ResolveOrder(Actor self, Order order)
		{
			if (order.OrderString == "SetUnitStance" && Info.EnableStances)
				SetStance(self, (UnitStance)order.ExtraData);
		}

		void INotifyDamage.Damaged(Actor self, AttackInfo e)
		{
			if (IsTraitDisabled || !self.IsIdle || Stance < UnitStance.ReturnFire)
				return;

			// Don't retaliate against healers
			if (e.Damage.Value < 0)
				return;

			var attacker = e.Attacker;
			if (attacker.Disposed)
				return;

			foreach (var dat in disableAutoTarget)
				if (dat.DisableAutoTarget(self))
					return;

			if (!attacker.IsInWorld)
			{
				// If the aggressor is in a transport, then attack the transport instead
				var passenger = attacker.TraitOrDefault<Passenger>();
				if (passenger != null && passenger.Transport != null)
					attacker = passenger.Transport;
			}

			// Don't fire at an invisible enemy when we can't move to reveal it
			var allowMove = allowMovement && Stance > UnitStance.Defend;
			if (!allowMove && !attacker.CanBeViewedByPlayer(self.Owner))
				return;

			// Not a lot we can do about things we can't hurt... although maybe we should automatically run away?
			var attackerAsTarget = Target.FromActor(attacker);
			if (!ActiveAttackBases.Any(a => a.HasAnyValidWeapons(attackerAsTarget)))
				return;

			// Don't retaliate against own units force-firing on us. It's usually not what the player wanted.
			if (attacker.AppearsFriendlyTo(self))
				return;

			Aggressor = attacker;

			Attack(self, Target.FromActor(Aggressor), allowMove);
		}

		void INotifyIdle.TickIdle(Actor self)
		{
			if (IsTraitDisabled || !Info.ScanOnIdle || Stance < UnitStance.Defend)
				return;

			var allowMove = allowMovement && Stance > UnitStance.Defend;
			var allowTurn = Info.AllowTurning && Stance > UnitStance.HoldFire;
			ScanAndAttack(self, allowMove, allowTurn);
		}

		void ITick.Tick(Actor self)
		{
			if (IsTraitDisabled)
				return;

			if (nextScanTime > 0)
				--nextScanTime;
		}

		public Target ScanForTarget(Actor self, bool allowMove, bool allowTurn, bool ignoreScanInterval = false)
		{
			if (!ignoreScanInterval && nextScanTime > 0)
			{
				return Target.Invalid;
			}

			AttackBase[] array = round10AttackBases;
			int i;
			for (i = 0; i < array.Length && array[i].IsTraitDisabled; i++)
			{
			}

			if (i == array.Length)
			{
				return Target.Invalid;
			}

			IDisableAutoTarget[] array2 = disableAutoTarget;
			for (int j = 0; j < array2.Length; j++)
			{
				if (array2[j].DisableAutoTarget(self))
				{
					return Target.Invalid;
				}
			}

			AutoTargetInfo info = Info;
			if (!ignoreScanInterval)
			{
				nextScanTime = self.World.SharedRandom.Next(info.MinimumScanTimeInterval, info.MaximumScanTimeInterval);
			}

			if (disableAutoTarget.Length != 0)
			{
				i = 0;
			}

			for (int k = i; k < array.Length; k++)
			{
				AttackBase attackBase = array[k];
				if (!attackBase.IsTraitDisabled)
				{
					PlayerRelationship playerRelationship = attackBase.UnforcedAttackTargetStances();
					if (playerRelationship != PlayerRelationship.None)
					{
						WDist scanRange = ((info.ScanRadius > 0) ? WDist.FromCells(info.ScanRadius) : attackBase.GetMaximumRange());
						return ChooseTarget(self, attackBase, playerRelationship, scanRange, allowMove, allowTurn);
					}
				}
			}

			return Target.Invalid;
		}

		public void ScanAndAttack(Actor self, bool allowMove, bool allowTurn)
		{
			var target = ScanForTarget(self, allowMove, allowTurn);
			if (target.Type != TargetType.Invalid)
				Attack(self, target, allowMove);
		}

		void Attack(Actor self, in Target target, bool allowMove)
		{
			foreach (var ab in ActiveAttackBases)
				ab.AttackTarget(target, AttackSource.AutoTarget, false, allowMove);
		}

		public bool HasValidTargetPriority(Actor self, Player owner, BitSet<TargetableType> targetTypes)
		{
			if (owner == null || Stance <= UnitStance.ReturnFire)
				return false;

			return activeTargetPriorities.Any(ati =>
			{
				// Incompatible relationship
				if (!ati.ValidRelationships.HasRelationship(self.Owner.RelationshipWith(owner)))
					return false;

				// Incompatible target types
				if (!ati.ValidTargets.Overlaps(targetTypes) || ati.InvalidTargets.Overlaps(targetTypes))
					return false;

				return true;
			});
		}

		private Target ChooseTarget(Actor self, AttackBase ab, PlayerRelationship attackStances, WDist scanRange, bool allowMove, bool allowTurn)
		{
			PriorityScratch priorityScratch = round8PriorityScratch ?? (round8PriorityScratch = new PriorityScratch());
			List<AutoTargetPriorityInfo> list = (priorityScratch.Busy ? new List<AutoTargetPriorityInfo>() : priorityScratch.Priorities);
			priorityScratch.Busy = true;
			try
			{
				Round10AddPriorities(list, this);
				if (list.Count == 0)
				{
					return Target.Invalid;
				}

				TargetScore score = new TargetScore
				{
					Target = Target.Invalid,
					Priority = int.MinValue
				};
				ActorMap actorMap = self.World.ActorMap as ActorMap;
				bool num = actorMap != null && attackStances == PlayerRelationship.Enemy;
				WPos centerPosition = self.CenterPosition;
				IEnumerable<Actor> enumerable;
				if (num)
				{
					enumerable = null;
				}
				else
				{
					enumerable = ((actorMap != null) ? actorMap.ActorsInCircle(centerPosition, scanRange) : self.World.FindActorsInCircle(centerPosition, scanRange));
				}

				bool flag = allowMove || ab.Info.TargetFrozenActors;
				FrozenActorLayer frozenActorLayer = (flag ? self.Owner.FrozenActorLayer : null);
				WPos origin = (flag ? self.CenterPosition : default(WPos));
				if (num)
				{
					Round8ScoreEnemies(actorMap, self, ab, centerPosition, scanRange, allowMove, allowTurn, list, ref score);
				}
				else
				{
					foreach (Actor item in enumerable)
					{
						Round8ScoreTarget(self, ab, attackStances, allowMove, allowTurn, list, Target.FromActor(item), ref score);
					}
				}

				if (flag)
				{
					using Round16FrozenQuery round16FrozenQuery = frozenActorLayer.Round16RentCircle(self.World, origin, scanRange);
					for (int i = 0; i < round16FrozenQuery.Count; i++)
					{
						FrozenActor frozenActor = round16FrozenQuery.At(i, origin, scanRange);
						if (frozenActor != null)
						{
							Round8ScoreTarget(self, ab, attackStances, allowMove, allowTurn, list, Target.FromFrozenActor(frozenActor), ref score);
						}
					}
				}

				return score.Target;
			}
			finally
			{
				if (list == priorityScratch.Priorities)
				{
					list.Clear();
					priorityScratch.Busy = false;
				}
			}
		}

		bool PreventsAutoTarget(Actor attacker, Actor target)
		{
			foreach (var deat in target.TraitsImplementing<IDisableEnemyAutoTarget>())
				if (deat.DisableEnemyAutoTarget(target, attacker))
					return true;

			return false;
		}

		private sealed class PriorityScratch
		{
			public readonly List<AutoTargetPriorityInfo> Priorities = new List<AutoTargetPriorityInfo>();
			public bool Busy;
		}

		private struct TargetScore
		{
			public Target Target;
			public int Priority;
			public int Distance;
		}

		private PriorityScratch round8PriorityScratch;

		private readonly AttackBase[] round10AttackBases;

		private AutoTargetPriority[] round10Priorities;

		private void Round8ScoreEnemies(ActorMap map, Actor self, AttackBase attack, WPos origin, WDist radius, bool allowMove, bool allowTurn, List<AutoTargetPriorityInfo> priorities, ref TargetScore score)
		{
			Rectangle rectangle = map.CircleQueryBins(origin, radius);
			int num = Math.Min(origin.X - radius.Length, origin.X + radius.Length);
			int num2 = Math.Max(origin.X - radius.Length, origin.X + radius.Length);
			int num3 = Math.Min(origin.Y - radius.Length, origin.Y + radius.Length);
			int num4 = Math.Max(origin.Y - radius.Length, origin.Y + radius.Length);
			long lengthSquared = radius.LengthSquared;
			for (int i = rectangle.Top; i <= rectangle.Bottom; i++)
			{
				for (int j = rectangle.Left; j <= rectangle.Right; j++)
				{
					foreach (Actor item in map.CircleQueryBin(i, j))
					{
						if (!item.IsInWorld)
						{
							continue;
						}

						if (item.Owner != null && self.Owner.RelationshipWith(item.Owner) == PlayerRelationship.Ally)
						{
							Type type = item.OccupiesSpace?.GetType();
							if (type == typeof(Mobile) || type == typeof(Building) || type == typeof(Aircraft))
							{
								continue;
							}
						}

						WPos a = item.CenterPosition;
						if (num <= a.X && a.X <= num2 && num3 <= a.Y && a.Y <= num4 && (a - origin).HorizontalLengthSquared <= lengthSquared)
						{
							Round8ScoreTarget(self, attack, PlayerRelationship.Enemy, allowMove, allowTurn, priorities, Target.FromActor(item), ref score);
						}
					}
				}
			}
		}

		private void Round8ScoreTarget(Actor self, AttackBase attack, PlayerRelationship stances, bool allowMove, bool allowTurn, List<AutoTargetPriorityInfo> priorities, Target target, ref TargetScore score)
		{
			BitSet<TargetableType> other;
			Player owner;
			if (target.Type == TargetType.Actor)
			{
				Actor actor = target.Actor;
				if (stances == PlayerRelationship.Enemy && !ActorExts.AppearsHostileTo(actor, self))
				{
					return;
				}

				other = actor.GetEnabledTargetTypes();
				if (PreventsAutoTarget(self, actor) || !actor.CanBeViewedByPlayer(self.Owner))
				{
					return;
				}

				owner = actor.Owner;
			}
			else
			{
				if (target.Type != TargetType.FrozenActor)
				{
					return;
				}

				owner = target.FrozenActor.Owner;
				if (stances == PlayerRelationship.Enemy && self.Owner.RelationshipWith(owner) == PlayerRelationship.Ally)
				{
					return;
				}

				other = target.FrozenActor.TargetTypes;
			}

			bool flag = false;
			int priority = score.Priority;
			PlayerRelationship relationship = self.Owner.RelationshipWith(owner);
			foreach (AutoTargetPriorityInfo priority2 in priorities)
			{
				if (priority2.Priority >= priority && priority2.ValidRelationships.HasRelationship(relationship) && priority2.ValidTargets.Overlaps(other) && !priority2.InvalidTargets.Overlaps(other))
				{
					priority = priority2.Priority;
					flag = true;
				}
			}

			if (flag && LocalDefense.HasUsableAutoTargetArmament(attack, self, target, allowMove) && (allowTurn || attack.TargetInFiringArc(self, in target, attack.Info.FacingTolerance)))
			{
				int length = (target.CenterPosition - self.CenterPosition).Length;
				if (score.Target.Type == TargetType.Invalid || priority > score.Priority || (priority == score.Priority && length < score.Distance))
				{
					score = new TargetScore
					{
						Target = target,
						Priority = priority,
						Distance = length
					};
				}
			}
		}

		private static void Round10AddPriorities(List<AutoTargetPriorityInfo> destination, AutoTarget source)
		{
			AutoTargetPriority[] array = source.round10Priorities;
			foreach (AutoTargetPriority autoTargetPriority in array)
			{
				if (!autoTargetPriority.IsTraitDisabled)
				{
					destination.Add(autoTargetPriority.Info);
				}
			}
		}
	}

	public class StanceInit : ValueActorInit<UnitStance>, ISingleInstanceInit
	{
		public StanceInit(TraitInfo info, UnitStance value)
			: base(info, value) { }
	}
}
