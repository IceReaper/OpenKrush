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
using Graphics;
using JetBrains.Annotations;
using OpenRA.Traits;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc(
	"A killed actor stays visible for a while, frozen as it died.",
	"The actor itself leaves the game at once, so it can no longer move, fire or be targeted: an effect shows its last",
	"picture. Attack frames are not frozen, the body shows its aim or idle sequence and turrets their turret sequence."
)]
public class FrozenOnDeathInfo : TraitInfo, Requires<HealthInfo>
{
	[Desc("The amount of ticks the death state will be visible.")]
	public readonly int Duration = 25;

	public override object Create(ActorInitializer init)
	{
		return new FrozenOnDeath(this);
	}
}

public class FrozenOnDeath : INotifyKilled
{
	private readonly FrozenOnDeathInfo info;

	public FrozenOnDeath(FrozenOnDeathInfo info)
	{
		this.info = info;
	}

	void INotifyKilled.Killed(Actor self, AttackInfo e)
	{
		FrozenOnDeath.LeaveAttackFrames(self);

		var corpse = new ActorPicture(self, this.info.Duration);
		self.World.AddFrameEndTask(w => w.Add(corpse));
	}

	// Frozen pictures never show a shot.
	public static void LeaveAttackFrames(Actor self)
	{
		var attackSequences = self.TraitsImplementing<OffsetsArmament>()
			.Select(armament => armament.FireSequence)
			.Concat(self.Info.TraitInfos<WithAimAttackAnimationInfo>().Select(info => info.SequenceFire))
			.Concat(self.Info.TraitInfos<WithAttackAnimationInfo>().Select(info => info.Sequence))
			.Where(sequence => !string.IsNullOrEmpty(sequence))
			.ToHashSet();

		bool IsAttack(Animation animation)
		{
			// Damage states prefix the sequence names, see RenderSprites.NormalizeSequence.
			var name = animation.CurrentSequence?.Name;

			return name != null && attackSequences.Any(sequence => name == sequence || name.EndsWith($"-{sequence}", StringComparison.Ordinal));
		}

		var aim = self.Info.TraitInfos<WithAimAttackAnimationInfo>().Select(info => info.SequenceAim).FirstOrDefault(sequence => !string.IsNullOrEmpty(sequence));

		foreach (var body in self.TraitsImplementing<WithSpriteBody>().Where(body => !body.IsTraitDisabled && IsAttack(body.DefaultAnimation)))
		{
			var sequence = aim != null && body.DefaultAnimation.HasSequence(aim) ? aim : body.Info.Sequence;
			body.DefaultAnimation.PlayRepeating(body.NormalizeSequence(self, sequence));
		}

		foreach (var turret in self.TraitsImplementing<WithSpriteTurret>().Where(turret => !turret.IsTraitDisabled && IsAttack(turret.DefaultAnimation)))
			turret.DefaultAnimation.PlayRepeating(turret.NormalizeSequence(self, turret.Info.Sequence));
	}
}
