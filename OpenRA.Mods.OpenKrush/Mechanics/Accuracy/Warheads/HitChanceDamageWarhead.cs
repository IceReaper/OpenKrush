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

namespace OpenRA.Mods.OpenKrush.Mechanics.Accuracy.Warheads;

using Common.Warheads;
using GameRules;
using JetBrains.Annotations;
using OpenRA.Traits;
using Traits;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc("Damages the target only if the firing actor's HitChance roll succeeds. A miss deals no damage at all.")]
public class HitChanceDamageWarhead : TargetDamageWarhead
{
	public override void DoImpact(in Target target, WarheadArgs args)
	{
		var firedBy = args.SourceActor;

		// The roll needs the shooter's veterancy. A dead shooter's shot still lands, unrolled.
		if (!firedBy.IsDead && firedBy.TraitOrDefault<HitChance>() is { } hitChance && !hitChance.Roll(firedBy))
			return;

		base.DoImpact(target, args);
	}
}
