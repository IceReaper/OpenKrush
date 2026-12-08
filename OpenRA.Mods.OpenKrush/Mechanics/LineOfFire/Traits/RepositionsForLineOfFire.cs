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

namespace OpenRA.Mods.OpenKrush.Mechanics.LineOfFire.Traits;

using Common.Traits;
using OpenRA.Activities;
using DataFromAssets.Traits;
using JetBrains.Annotations;
using OpenRA.Traits;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc("Moves to a spot with a clear line of fire when a building or wall keeps the unit from shooting.")]
public class RepositionsForLineOfFireInfo : TraitInfo, Requires<MobileInfo>
{
	[Desc("Ticks the line of fire has to stay blocked before the unit moves.")]
	public readonly int Delay = 15;

	[Desc("Ticks between two attempts to find a better spot.")]
	public readonly int RetryDelay = 75;

	[Desc("Cells checked for a clear line of fire, nearest first.")]
	public readonly int MaximumCandidates = 300;

	public override object Create(ActorInitializer init)
	{
		return new RepositionsForLineOfFire(init.Self, this);
	}
}

public class RepositionsForLineOfFire : ITick, INotifyCreated
{
	private readonly RepositionsForLineOfFireInfo info;
	private readonly Mobile mobile;
	private OffsetsArmament[] armaments = Array.Empty<OffsetsArmament>();
	private int nextAttempt;

	public RepositionsForLineOfFire(Actor self, RepositionsForLineOfFireInfo info)
	{
		this.info = info;
		this.mobile = self.Trait<Mobile>();
	}

	void INotifyCreated.Created(Actor self)
	{
		this.armaments = self.TraitsImplementing<OffsetsArmament>().ToArray();
	}

	void ITick.Tick(Actor self)
	{
		var now = self.World.WorldTick;

		if (now < this.nextAttempt)
			return;

		// Armaments only check the line when ready to fire, so a recent check counts as still blocked.
		var armament = this.armaments.FirstOrDefault(
			armament => armament.ObstructedSince != -1
				&& armament.LastObstructed >= now - armament.Weapon.ReloadDelay - 1
				&& now - armament.ObstructedSince >= this.info.Delay
		);

		if (armament == null || !armament.ObstructedTarget.IsValidFor(self))
			return;

		// Only an attack still running moves the unit: after a new order, the old target is forgotten. The attack may
		// run inside another activity, like an attack move, and has children of its own, like the move into range:
		// the move goes into the attack itself, queued there it starts once the unit stands in a cell again.
		var attack = self.CurrentActivity?.ActivitiesImplementing<IActivityNotifyStanceChanged>().OfType<Activity>().FirstOrDefault();

		armament.ResetObstruction();

		if (attack == null)
			return;

		this.nextAttempt = now + this.info.RetryDelay;

		var cell = this.FindSpot(self, armament);

		if (cell == null)
			return;

		// Moving as part of the attack keeps the attack going once the spot is reached.
		attack.QueueChild(this.mobile.MoveTo(cell.Value, 0));
	}

	private CPos? FindSpot(Actor self, OffsetsArmament armament)
	{
		var map = self.World.Map;
		var target = armament.ObstructedTarget;
		var maxRange = armament.MaxRange().Length - 512;
		var minRange = armament.Weapon.MinRange.Length;
		var targetCell = map.CellContaining(target.CenterPosition);

		// Spots in range of the target, the ones closest to the unit first.
		var candidates = map.FindTilesInAnnulus(targetCell, minRange / 1024, maxRange / 1024)
			.OrderBy(cell => (cell - self.Location).LengthSquared)
			.Take(this.info.MaximumCandidates);

		var pathFinder = self.World.WorldActor.Trait<IPathFinder>();

		foreach (var cell in candidates)
		{
			var position = map.CenterOfCell(cell);

			if (!this.mobile.CanEnterCell(cell, null, BlockedByActor.Immovable))
				continue;

			// A target on a hill is shot at from its top: the nearest spot there may lie right behind the cliff,
			// which only the way around reaches, if any.
			if (!pathFinder.PathExistsForLocomotor(this.mobile.Locomotor, self.Location, cell))
				continue;

			if (!LineOfFire.IsObstructed(self, position, target, armament.Weapon))
				return cell;
		}

		return null;
	}
}
