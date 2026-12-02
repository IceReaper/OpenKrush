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

namespace OpenRA.Mods.OpenKrush.Mechanics.Misc.Traits;

using Common.Traits;
using Common.Traits.Render;
using DataFromAssets.Traits;
using JetBrains.Annotations;
using OpenRA.Traits;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
public class WithAimAttackAnimationInfo : TraitInfo, Requires<WithSpriteBodyInfo>
{
	[Desc("Displayed while attacking.")]
	[SequenceReference]
	public readonly string SequenceFire = "";

	[Desc("Displayed while attacking.")]
	[SequenceReference]
	public readonly string SequenceAim = "";

	public override object Create(ActorInitializer init)
	{
		return new WithAimAttackAnimation(init, this);
	}
}

public class WithAimAttackAnimation : ITick, INotifyAttack, INotifyAiming, INotifyCreated
{
	private readonly WithAimAttackAnimationInfo info;
	private readonly WithSpriteBody wsb;
	private OffsetsArmament[] frameDriven = Array.Empty<OffsetsArmament>();
	private OffsetsArmament? shown;
	private bool aiming;

	public WithAimAttackAnimation(ActorInitializer init, WithAimAttackAnimationInfo info)
	{
		this.info = info;
		this.wsb = init.Self.TraitOrDefault<WithSpriteBody>();
	}

	void INotifyCreated.Created(Actor self)
	{
		this.frameDriven = self.TraitsImplementing<OffsetsArmament>().Where(a => a.IsFrameDriven).ToArray();
	}

	void INotifyAttack.Attacking(Actor self, in Target target, Armament a, Barrel barrel)
	{
		if (a is not OffsetsArmament { IsFrameDriven: true })
			this.wsb.PlayCustomAnimation(self, this.info.SequenceFire);
	}

	void INotifyAttack.PreparingAttack(Actor self, in Target target, Armament a, Barrel barrel)
	{
	}

	void ITick.Tick(Actor self)
	{
		if (this.frameDriven.Length > 0)
		{
			this.ShowFireFrame(self);

			return;
		}

		if (!string.IsNullOrEmpty(this.info.SequenceAim) && this.aiming && this.wsb.DefaultAnimation.CurrentSequence.Name == "idle")
			this.wsb.PlayCustomAnimation(self, this.info.SequenceAim);
	}

	// Shows the frame the armament is at. Between passes KKnD2 holds the last attack frame while the unit keeps
	// attacking, and shows its stand animation before the first pass.
	private void ShowFireFrame(Actor self)
	{
		var armament = this.frameDriven.FirstOrDefault(a => a.InPass)
			?? (this.aiming ? this.frameDriven.FirstOrDefault(a => a.FireFrame >= 0) : null);

		if (armament == this.shown)
			return;

		this.shown = armament;

		if (armament == null)
			this.wsb.CancelCustomAnimation(self);
		else
			this.wsb.DefaultAnimation.PlayFetchIndex(this.wsb.NormalizeSequence(self, armament.FireSequence), () => Math.Max(0, armament.FireFrame));
	}

	void INotifyAiming.StartedAiming(Actor self, AttackBase attack)
	{
		this.aiming = true;
	}

	void INotifyAiming.StoppedAiming(Actor self, AttackBase attack)
	{
		this.aiming = false;
	}
}
