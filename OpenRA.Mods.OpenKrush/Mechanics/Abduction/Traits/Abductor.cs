#region Copyright & License Information

/*
 * Copyright 2007-2026 The OpenKrush Developers (see AUTHORS)
 * This file is part of OpenKrush, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */

#endregion

namespace OpenRA.Mods.OpenKrush.Mechanics.Abduction.Traits;

using Common.Traits;
using Effects;
using JetBrains.Annotations;
using OpenRA.Traits;
using Primitives;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc(
	"Hovering over its attack target, the actor abducts all infantry below it instead of attacking.",
	"Abducted actors are replaced by a sprite rising up to the abductor, see Abductable."
)]
public class AbductorInfo : ConditionalTraitInfo, Requires<AttackFollowInfo>, Requires<IHealthInfo>
{
	[Desc("Cells below the actor, relative to its own cell, searched for abductable actors.")]
	public readonly CVec[] Cells = [new(0, 0), new(1, 0), new(0, 1), new(1, 1)];

	[Desc("Horizontal distance to the attack target within which the actor abducts.")]
	public readonly WDist Range = WDist.FromCells(1);

	[Desc("Ticks an abduction lasts.")]
	public readonly int Duration = 61;

	[Desc("Ticks between grabbing all abductable actors in the cells.")]
	public readonly int Interval = 8;

	[GrantedConditionReference]
	[Desc("Condition granted while abducting.")]
	public readonly string Condition = "abducting";

	[FieldLoader.Require]
	[Desc("Image of the abducted actor's sprite.")]
	public readonly string Image = "";

	[SequenceReference(nameof(Image))]
	[Desc("Sequence of the abducted actor's sprite.")]
	public readonly string Sequence = "abducted";

	[PaletteReference]
	[Desc("Palette of the abducted actor's sprite.")]
	public readonly string? Palette;

	[Desc("Height below the abductor at which an abducted actor vanishes.")]
	public readonly WDist ArrivalDepth = new(768);

	[Desc("Fastest and slowest rise to the abductor, in ticks, picked at random per abducted actor.")]
	public readonly int[] RiseDuration = [18, 41];

	[Desc("Damage types of the damage killing the abductor, see Abductable.")]
	public readonly BitSet<DamageType> KillDamageTypes;

	[Desc("Sound played when an abducted actor kills the abductor.")]
	public readonly string? KillSound;

	public override object Create(ActorInitializer init)
	{
		return new Abductor(init.Self, this);
	}
}

public class Abductor : ConditionalTrait<AbductorInfo>, ITick
{
	private readonly AttackFollow attack;
	private readonly IHealth health;
	private int remaining;
	private int token = Actor.InvalidConditionToken;

	public Abductor(Actor self, AbductorInfo info)
		: base(info)
	{
		this.attack = self.Trait<AttackFollow>();
		this.health = self.Trait<IHealth>();
	}

	void ITick.Tick(Actor self)
	{
		if (this.remaining > 0)
		{
			if (--this.remaining % this.Info.Interval == 0)
				this.Grab(self);

			if (this.remaining == 0)
				this.token = self.RevokeCondition(this.token);

			return;
		}

		if (this.IsTraitDisabled || !this.InRange(self) || !this.Victims(self).Any())
			return;

		this.remaining = this.Info.Duration;
		this.token = self.GrantCondition(this.Info.Condition);
		this.Grab(self);
	}

	private bool InRange(Actor self)
	{
		var target = this.attack.RequestedTarget;

		if (target.Type == TargetType.Invalid)
			return false;

		var delta = target.CenterPosition - self.CenterPosition;

		return new WVec(delta.X, delta.Y, 0).Length < this.Info.Range.Length;
	}

	// As in KKnD2, any infantry below is taken, own and allied ones too.
	private IEnumerable<Actor> Victims(Actor self)
	{
		return this.Info.Cells.SelectMany(offset => self.World.ActorMap.GetActorsAt(self.Location + offset))
			.Where(actor => actor.IsInWorld && !actor.IsDead && actor.Info.HasTraitInfo<AbductableInfo>())
			.Distinct();
	}

	private void Grab(Actor self)
	{
		foreach (var victim in this.Victims(self).ToArray())
		{
			var outcome = victim.Info.TraitInfo<AbductableInfo>().Outcome;
			var owner = victim.Owner;
			var duration = self.World.SharedRandom.Next(this.Info.RiseDuration[0], this.Info.RiseDuration[1] + 1);

			self.World.Add(
				new AbductedEffect(self, victim.CenterPosition, this.Info, duration, () => this.Arrive(self, owner, outcome))
			);

			victim.Dispose();
		}
	}

	private void Arrive(Actor self, Player owner, AbductionOutcome outcome)
	{
		if (self.IsDead || !self.IsInWorld)
			return;

		switch (outcome)
		{
			case AbductionOutcome.KillAbductor:
				if (this.Info.KillSound != null)
					Game.Sound.Play(SoundType.World, this.Info.KillSound, self.CenterPosition);

				self.InflictDamage(owner.PlayerActor, new(this.health.MaxHP + 1, this.Info.KillDamageTypes));

				break;

			case AbductionOutcome.HealAbductor:
				self.InflictDamage(self, new(-(this.health.MaxHP - this.health.HP)));

				break;

			case AbductionOutcome.None:
				break;

			default:
				throw new ArgumentOutOfRangeException(nameof(outcome), outcome, null);
		}
	}
}
