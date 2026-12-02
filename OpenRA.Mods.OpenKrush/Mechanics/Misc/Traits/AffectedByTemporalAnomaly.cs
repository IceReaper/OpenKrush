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

using Common.Effects;
using Common.Traits;
using Docking;
using Docking.Activities;
using Effects;
using JetBrains.Annotations;
using OpenRA.Traits;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc(
	"KKnD2 temporal anomaly (StartBlastDisplacement, HideDuringDisplacement, ReappearAwayFromAttacker, EndDisplacement):",
	"a unit hit by a TemporalAnomalyWarhead vanishes for a while and reappears further away from the anomaly's center.",
	"While displaced it leaves the world like a passenger: it cannot act, be hit or be selected, but still counts as alive."
)]
public class AffectedByTemporalAnomalyInfo : TraitInfo<AffectedByTemporalAnomaly>, Requires<IPositionableInfo>
{
	[Desc("Ticks the unit stays visible but frozen before it vanishes, and stays hidden after it moved.")]
	public readonly int EffectDuration = 16;

	[Desc("Ticks the unit is gone, a random value in this range.")]
	public readonly int[] HiddenDuration = [151, 180];

	[Desc("How far the unit reappears from where it was, away from the anomaly's center.")]
	public readonly int Distance = 3;

	public readonly string? Image;

	[SequenceReference(nameof(Image), allowNullImage: true)]
	public readonly string? Sequence;

	[PaletteReference]
	public readonly string? Palette;
}

public class AffectedByTemporalAnomaly
{
	private bool displaced;

	// Units docked at a building or still rolling out of their factory are locked to it: the anomaly leaves them alone.
	public static bool IsLocked(Actor self)
	{
		var activity = self.CurrentActivity;

		return activity != null
			&& (activity.ActivitiesImplementing<Mobile.ReturnToCellActivity>().Any()
				|| activity.ActivitiesImplementing<IDockingActivity>().Any(docking => docking.DockingState > DockingState.Waiting));
	}

	public void Displace(Actor self, CPos origin)
	{
		if (this.displaced || !self.IsInWorld)
			return;

		this.displaced = true;

		var info = self.Info.TraitInfo<AffectedByTemporalAnomalyInfo>();
		var world = self.World;
		var hidden = world.SharedRandom.Next(info.HiddenDuration[0], info.HiddenDuration[^1] + 1);

		FrozenOnDeath.LeaveAttackFrames(self);

		world.AddFrameEndTask(
			w =>
			{
				if (!self.IsInWorld)
					return;

				w.Remove(self);
				w.Add(new ActorPicture(self, info.EffectDuration));
				this.Effect(w, self.CenterPosition, info);
				w.Add(new DelayedAction(info.EffectDuration + hidden, () => this.Reappear(self, origin, info)));
			}
		);
	}

	private void Reappear(Actor self, CPos origin, AffectedByTemporalAnomalyInfo info)
	{
		if (self.IsDead)
			return;

		var world = self.World;
		var positionable = self.Trait<IPositionable>();
		var destination = AffectedByTemporalAnomaly.Destination(world, self.Location, origin, info.Distance, positionable);

		positionable.SetPosition(self, destination);

		// Its orders carry on from the new cell, as KKnD2's EndDisplacement re-picks the unit's order step. A move into
		// the next cell counts as done.
		self.Teleported();
		this.Effect(world, self.CenterPosition, info);

		world.Add(
			new DelayedAction(
				info.EffectDuration,
				() =>
				{
					this.displaced = false;

					if (self.IsDead)
						return;

					world.Add(self);
				}
			)
		);
	}

	// Away from the anomaly's center, north when the unit stood on its cell; the nearest free cell when that is blocked.
	private static CPos Destination(World world, CPos location, CPos origin, int distance, IPositionable positionable)
	{
		var delta = location - origin;
		var length = Math.Sqrt(delta.X * delta.X + delta.Y * delta.Y);

		var target = length == 0
			? location + new CVec(0, -distance)
			: location + new CVec((int)Math.Round(delta.X * distance / length), (int)Math.Round(delta.Y * distance / length));

		target = world.Map.Clamp(target);

		foreach (var cell in world.Map.FindTilesInCircle(target, 10))
		{
			if (positionable.CanEnterCell(cell))
				return cell;
		}

		return location;
	}

	private void Effect(World world, WPos position, AffectedByTemporalAnomalyInfo info)
	{
		if (info.Image != null && info.Sequence != null)
			world.Add(new SpriteEffect(position, world, info.Image, info.Sequence, info.Palette));
	}
}
