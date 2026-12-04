#region Copyright & License Information

/*
 * Copyright 2007-2022 The OpenKrush Developers (see AUTHORS)
 * This file is part of OpenKrush, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */

#endregion

namespace OpenRA.Mods.OpenKrush.Mechanics.Veterancy.Traits;

using Common.Traits;
using JetBrains.Annotations;
using OpenRA.Traits;
using Primitives;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc("Heals the actor by a share of the damage it deals to enemies, as KKnD2's Gort does.")]
public class HealsOnDamageDealtInfo : TraitInfo, Requires<HealthInfo>
{
	[Desc("Percentage of the damage dealt that is healed.")]
	public readonly int Percentage = 25;

	[Desc("Damage to actors with any of these target types does not heal.")]
	public readonly BitSet<TargetableType> InvalidTargetTypes;

	[Desc("Apply the healing using these damagetypes.")]
	public readonly BitSet<DamageType> DamageTypes;

	public override object Create(ActorInitializer init)
	{
		return new HealsOnDamageDealt(init.Self, this);
	}
}

public class HealsOnDamageDealt : INotifyAppliedDamage
{
	private readonly HealsOnDamageDealtInfo info;
	private readonly Health health;

	public HealsOnDamageDealt(Actor self, HealsOnDamageDealtInfo info)
	{
		this.info = info;
		this.health = self.Trait<Health>();
	}

	void INotifyAppliedDamage.AppliedDamage(Actor self, Actor damaged, AttackInfo e)
	{
		if (e.Damage.Value <= 0 || self.IsDead || self.Owner.RelationshipWith(damaged.Owner) != PlayerRelationship.Enemy)
			return;

		if (damaged.GetEnabledTargetTypes().Overlaps(this.info.InvalidTargetTypes))
			return;

		var amount = e.Damage.Value * this.info.Percentage / 100;

		if (amount > 0)
			this.health.InflictDamage(self, self, new(-amount, this.info.DamageTypes), true);
	}
}
