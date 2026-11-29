// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Runtime.InteropServices;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.InfantryRegeneration;

public sealed class InfantryRegeneration : ConditionalTrait<InfantryRegenerationInfo>, ITick, INotifyDamage, INotifyAttack
{
	private readonly Actor actor;

	private readonly IHealth health;

	private readonly Action<World> applyHealing;

	[Sync]
	private int nextHealTick;

	public InfantryRegeneration(Actor self, InfantryRegenerationInfo info)
		: base(info)
	{
		actor = self;
		health = self.Trait<IHealth>();
		applyHealing = ApplyHealing;
		nextHealTick = self.World.WorldTick + info.CombatDelay;
	}

	private void ResetCooldown(Actor self)
	{
		nextHealTick = self.World.WorldTick + Info.CombatDelay;
	}

	private bool CanHeal()
	{
		if (actor.IsInWorld && !actor.IsDead && !IsTraitDisabled && health.HP > 0 && health.HP < health.MaxHP)
		{
			return actor.World.WorldTick >= nextHealTick;
		}
		return false;
	}

	void ITick.Tick(Actor self)
	{
		if (CanHeal())
		{
			self.World.AddFrameEndTask(applyHealing);
		}
	}

	private void ApplyHealing(World world)
	{
		if (CanHeal())
		{
			nextHealTick = world.WorldTick + Math.Max(1, Info.Interval);
			int num = Math.Max(1, (int)((long)health.MaxHP * (long)Info.Percentage / 100));
			actor.InflictDamage(actor, new Damage(-num));
		}
	}

	void INotifyDamage.Damaged(Actor self, AttackInfo e)
	{
		if (e.Damage.Value > 0)
		{
			ResetCooldown(self);
		}
	}

	void INotifyAttack.Attacking(Actor self, in Target target, Armament armament, Barrel barrel)
	{
		ResetCooldown(self);
	}

	void INotifyAttack.PreparingAttack(Actor self, in Target target, Armament armament, Barrel barrel)
	{
		ResetCooldown(self);
	}
}
