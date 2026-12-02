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

namespace OpenRA.Mods.OpenKrush.Mechanics.Misc.Warheads;

using Common.Effects;
using Common.Traits;
using Common.Warheads;
using GameRules;
using JetBrains.Annotations;
using OpenRA.Traits;
using Traits;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc(
	"The temporal anomaly of the KKnD2 LTA (Aura weapon script, TakeBlastHit): it spreads around the shooter instead of",
	"the target. It damages everything valid within Range except the shooter's own units, and displaces the survivors,",
	"see AffectedByTemporalAnomaly."
)]
public class TemporalAnomalyWarhead : DamageWarhead
{
	public readonly WDist Range = WDist.Zero;

	public readonly string? Image;

	[SequenceReference(nameof(Image), allowNullImage: true)]
	public readonly string? Sequence;

	[PaletteReference]
	public readonly string? Palette;

	// The anomaly never hits the target alone, not even when fired at an actor.
	public override void DoImpact(in Target target, WarheadArgs args)
	{
		if (target.Type != TargetType.Invalid)
			this.DoImpact(target.CenterPosition, args.SourceActor, args);
	}

	protected override void DoImpact(WPos pos, Actor firedBy, WarheadArgs args)
	{
		var world = firedBy.World;
		var center = firedBy.IsInWorld ? firedBy.CenterPosition : args.Source ?? pos;
		var origin = world.Map.CellContaining(center);

		if (this.Image != null && this.Sequence != null)
			world.AddFrameEndTask(w => w.Add(new SpriteEffect(center, w, this.Image, this.Sequence, this.Palette)));

		foreach (var victim in world.FindActorsInCircle(center, this.Range).ToArray())
		{
			if (victim == firedBy || victim.Owner == firedBy.Owner || !this.IsValidAgainst(victim, firedBy)
				|| victim.TraitOrDefault<AffectedByTemporalAnomaly>() is not { } affected || AffectedByTemporalAnomaly.IsLocked(victim))
				continue;

			var shape = victim.TraitsImplementing<HitShape>().FirstOrDefault(shape => !shape.IsTraitDisabled);

			if (shape == null)
				continue;

			this.InflictDamage(victim, firedBy, shape, args);

			if (!victim.IsDead)
				affected.Displace(victim, origin);
		}
	}
}
