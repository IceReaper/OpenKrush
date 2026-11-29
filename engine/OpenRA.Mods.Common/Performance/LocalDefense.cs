// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using System.Runtime.CompilerServices;
using OpenRA.GameRules;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Common.Performance;

public static class LocalDefense
{
	public const int ChaseCells = 3;

	private static readonly WDist AssistRange = WDist.FromCells(5);

	private static readonly WDist AimWidth = new WDist(512);

	private static readonly ConditionalWeakTable<Actor, DefenseTiming> timing = new ConditionalWeakTable<Actor, DefenseTiming>();

	public static bool HasUsableArmament(IEnumerable<Armament> weapons, Actor self, Target target, bool allowMove)
	{
		bool flag = false;
		foreach (Armament weapon in weapons)
		{
			if (allowMove || !self.Info.HasTraitInfo<MobileInfo>() || !Blockable(weapon))
			{
				return true;
			}
			flag = true;
		}
		if (flag)
		{
			return Clear(self, self.CenterPosition, target);
		}
		return false;
	}

	private static bool Blockable(Armament weapon)
	{
		if (weapon.Weapon.Projectile is IBlockableProjectile blockableProjectile)
		{
			return blockableProjectile.IsBlockable();
		}
		return false;
	}

	private static bool Clear(Actor self, WPos origin, Target target)
	{
		WPos hit;
		return !ProjectileLinePerformance.InstantHitBlocking(self.World, self.Owner, origin, target.CenterPosition, AimWidth, out hit, self);
	}

	public static bool Active(Actor self, AutoTarget auto)
	{
		if (self.Owner.WinState == WinState.Lost || auto == null || auto.IsTraitDisabled || !auto.Info.AllowMovement || auto.Stance != UnitStance.Defend)
		{
			return false;
		}
		foreach (IDisableAutoTarget item in self.TraitsImplementing<IDisableAutoTarget>())
		{
			if (item.DisableAutoTarget(self))
			{
				return false;
			}
		}
		return true;
	}

	public static bool HostileVisible(Actor self, Actor attacker)
	{
		if (attacker != null && attacker.IsInWorld && !attacker.IsDead && !attacker.Disposed && self.Owner.RelationshipWith(attacker.Owner) == PlayerRelationship.Enemy && ActorExts.AppearsHostileTo(attacker, self))
		{
			return attacker.CanBeViewedByPlayer(self.Owner);
		}
		return false;
	}

	public static AttackBase FindWeapon(Actor self, AutoTarget auto, Target target, WPos origin, int reachBonus, bool requireClear)
	{
		foreach (AttackBase activeAttackBasis in auto.ActiveAttackBases)
		{
			if (activeAttackBasis.IsTraitPaused)
			{
				continue;
			}
			bool flag = false;
			bool flag2 = false;
			foreach (Armament item in activeAttackBasis.ChooseArmamentsForTarget(target, forceAttack: false))
			{
				WDist range = new WDist(item.MaxRange().Length + reachBonus);
				if (target.IsInRange(origin, range) && (reachBonus > 0 || item.Weapon.MinRange.Length <= 0 || !target.IsInRange(origin, item.Weapon.MinRange)))
				{
					flag = true;
					if (!Blockable(item))
					{
						flag2 = true;
					}
				}
			}
			if (flag && ((!requireClear | flag2) || Clear(self, origin, target)))
			{
				return activeAttackBasis;
			}
		}
		return null;
	}

	public static void OnDamage(Actor victim, AttackInfo info)
	{
		if (info.Damage.Value <= 0 || !victim.IsInWorld || victim.Owner.NonCombatant || !HostileVisible(victim, info.Attacker))
		{
			return;
		}
		int worldTick = victim.World.WorldTick;
		DefenseTiming orCreateValue = timing.GetOrCreateValue(victim);
		if (worldTick < orCreateValue.AlertAfter)
		{
			return;
		}
		orCreateValue.AlertAfter = worldTick + 12;
		Actor attacker = info.Attacker;
		Target target = Target.FromActor(attacker);
		foreach (Actor item in victim.World.FindActorsInCircle(victim.CenterPosition, AssistRange))
		{
			if (!item.IsIdle || !item.IsInWorld || item.IsDead || item.Disposed || victim.Owner.RelationshipWith(item.Owner) != PlayerRelationship.Ally)
			{
				continue;
			}
			Mobile mobile = item.TraitOrDefault<Mobile>();
			if (mobile == null || mobile.IsTraitDisabled || mobile.IsTraitPaused || !mobile.CanInteractWithGroundLayer(item))
			{
				continue;
			}
			AutoTarget autoTarget = item.TraitOrDefault<AutoTarget>();
			if (!Active(item, autoTarget) || !HostileVisible(item, attacker) || !autoTarget.HasValidTargetPriority(item, attacker.Owner, attacker.GetEnabledTargetTypes()))
			{
				continue;
			}
			bool flag = false;
			foreach (IDisableEnemyAutoTarget item2 in attacker.TraitsImplementing<IDisableEnemyAutoTarget>())
			{
				if (item2.DisableEnemyAutoTarget(attacker, item))
				{
					flag = true;
					break;
				}
			}
			if (!flag)
			{
				DefenseTiming orCreateValue2 = timing.GetOrCreateValue(item);
				if (worldTick >= orCreateValue2.RespondAfter && FindWeapon(item, autoTarget, target, item.CenterPosition, WDist.FromCells(3).Length, requireClear: false) != null)
				{
					item.QueueActivity(new LocalDefenseActivity(item, attacker, autoTarget, mobile, orCreateValue2));
				}
			}
		}
	}

	internal static bool HasUsableAutoTargetArmament(AttackBase attack, Actor self, Target target, bool allowMove)
	{
		bool flag = false;
		foreach (Armament item in attack.ChooseArmamentsForTarget(target, forceAttack: false))
		{
			if (allowMove || (target.IsInRange(self.CenterPosition, item.MaxRange()) && !target.IsInRange(self.CenterPosition, item.Weapon.MinRange)))
			{
				if (allowMove || !self.Info.HasTraitInfo<MobileInfo>() || !Blockable(item))
				{
					return true;
				}
				flag = true;
			}
		}
		if (flag)
		{
			return Clear(self, self.CenterPosition, target);
		}
		return false;
	}
}
