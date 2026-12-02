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

namespace OpenRA.Mods.OpenKrush.Mechanics.Misc.Traits;

using Activities;
using Common.Activities;
using Common.Traits;
using JetBrains.Annotations;
using OpenRA.Traits;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc(
	"As in KKnD2 (ReturnPlaneHome, AwaitOverflyRearm): a plane lands where it last took off once its attack ends.",
	"Out of ammo during an attack it does so too, waits there until ReloadAmmoPool refilled it, then resumes the attack."
)]
public class ReturnsHomeInfo : TraitInfo<ReturnsHome>, Requires<AmmoPoolInfo>, Requires<AircraftInfo>;

public class ReturnsHome : INotifyCreated, INotifyTakeOff, IResupplyAircraft, ITick, INotifyBecomingIdle
{
	private AmmoPool[] ammoPools = [];
	private CPos home;
	private bool attacking;

	void INotifyCreated.Created(Actor self)
	{
		this.ammoPools = self.TraitsImplementing<AmmoPool>().ToArray();
		this.home = self.Location;
	}

	void INotifyTakeOff.TakeOff(Actor self)
	{
		this.home = self.Location;
	}

	Activity IResupplyAircraft.ResupplyActivity(Actor self)
	{
		var land = this.LandAtHome(self);
		land.Queue(new WaitFor(() => this.ammoPools.All(pool => pool.HasFullAmmo)));

		return land;
	}

	void ITick.Tick(Actor self)
	{
		if (self.CurrentActivity != null)
			this.attacking = self.CurrentActivity is FlyAttack;
	}

	// Only an ended attack sends the plane home: after a move it lands where it was sent.
	void INotifyBecomingIdle.OnBecomingIdle(Actor self)
	{
		if (!this.attacking || self.World.Map.DistanceAboveTerrain(self.CenterPosition).Length <= 0)
			return;

		this.attacking = false;
		self.QueueActivity(false, this.LandAtHome(self));
	}

	private Land LandAtHome(Actor self)
	{
		return new Land(self, Target.FromCell(self.World, this.home));
	}
}
