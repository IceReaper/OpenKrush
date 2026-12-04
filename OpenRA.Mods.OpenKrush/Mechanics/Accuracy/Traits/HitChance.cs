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

namespace OpenRA.Mods.OpenKrush.Mechanics.Accuracy.Traits;

using JetBrains.Annotations;
using OpenRA.Traits;
using Veterancy.Traits;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc("Chance of this actor's HitChanceDamage warheads to hit, as KKnD rolls it for direct fire.")]
public class HitChanceInfo : TraitInfo
{
	[Desc("Chance to hit in percent.")]
	public readonly int Chance = 100;

	[Desc("Additional chance in percent per veterancy level.")]
	public readonly int[] VeterancyBonus = { 10, 20 };

	[Desc("Highest chance in percent, including the veterancy bonus.")]
	public readonly int Maximum = 99;

	public override object Create(ActorInitializer init)
	{
		return new HitChance(init.Self, this);
	}
}

public class HitChance
{
	private readonly HitChanceInfo info;
	private readonly Veterancy? veterancy;

	public HitChance(Actor self, HitChanceInfo info)
	{
		this.info = info;
		this.veterancy = self.TraitOrDefault<Veterancy>();
	}

	public bool Roll(Actor self)
	{
		var level = this.veterancy?.Level ?? 0;
		var chance = Math.Min(this.info.Chance + (level == 0 ? 0 : this.info.VeterancyBonus[level - 1]), this.info.Maximum);

		return self.World.SharedRandom.Next(100) < chance;
	}
}
