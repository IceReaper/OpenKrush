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

using Common.Traits;
using Common.Traits.Render;
using DataFromAssets.Traits;
using JetBrains.Annotations;
using OpenRA.Traits;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc("Picks the body animation of a KKnD2 aircraft from its flight state: parked, taking off, landing, flying level, banking.")]
public class WithAircraftAnimationInfo : TraitInfo, Requires<WithSpriteBodyInfo>, Requires<AircraftInfo>
{
	[Desc("On the ground.")]
	[SequenceReference]
	public readonly string Parked = "parked";

	[Desc("Climbing vertically, frames advance with the altitude up to TakeoffHeight.")]
	[SequenceReference]
	public readonly string Takeoff = "takeoff";

	[Desc("Hovering or descending vertically, frames advance as the altitude drops to the ground.")]
	[SequenceReference]
	public readonly string Landing = "landing";

	[Desc("Flying straight.")]
	[SequenceReference]
	public readonly string Level = "idle";

	[Desc("Turning counter-clockwise.")]
	[SequenceReference]
	public readonly string BankLeft = "bank-left";

	[Desc("Turning clockwise.")]
	[SequenceReference]
	public readonly string BankRight = "bank-right";

	[Desc("KKnD2 ends the takeoff animation at a quarter of the cruise altitude.")]
	public readonly WDist TakeoffHeight = new(1024);

	public override object Create(ActorInitializer init)
	{
		return new WithAircraftAnimation(init, this);
	}
}

public class WithAircraftAnimation : ITick, INotifyCreated
{
	private readonly WithAircraftAnimationInfo info;
	private readonly WithSpriteBody body;
	private readonly IFacing facing;
	private WAngle lastFacing;
	private int lastAltitude;
	private WPos lastPosition;
	private int landingHeight;
	private OffsetsArmament[] firing = Array.Empty<OffsetsArmament>();
	private string? current;
	private int vertical;

	public WithAircraftAnimation(ActorInitializer init, WithAircraftAnimationInfo info)
	{
		this.info = info;
		this.body = init.Self.Trait<WithSpriteBody>();
		this.facing = init.Self.Trait<IFacing>();
		this.lastFacing = this.facing.Facing;
	}

	// Armaments with an animation of their own, like the fighter's: shown while the simulation steps through it.
	// An armament on a rendered turret, like the pteranodon's, animates that turret instead of the body.
	void INotifyCreated.Created(Actor self)
	{
		var turrets = self.TraitsImplementing<WithOffsetsSpriteTurret>().Select(t => t.Info.Turret).ToHashSet();

		this.firing = self.TraitsImplementing<OffsetsArmament>()
			.Where(a => a.IsFrameDriven && a.FireSequence != this.info.Level && !turrets.Contains(a.Info.Turret))
			.ToArray();
	}

	void ITick.Tick(Actor self)
	{
		var altitude = self.World.Map.DistanceAboveTerrain(self.CenterPosition).Length;
		var turn = (this.facing.Facing - this.lastFacing).Angle;
		var climb = altitude - this.lastAltitude;
		var moving = (self.CenterPosition - this.lastPosition).HorizontalLengthSquared != 0;
		this.lastFacing = this.facing.Facing;
		this.lastAltitude = altitude;
		this.lastPosition = self.CenterPosition;

		var armament = this.firing.FirstOrDefault(a => a.InPass);

		if (armament != null)
		{
			if (this.current != armament.FireSequence)
			{
				this.current = armament.FireSequence;
				this.body.DefaultAnimation.PlayFetchIndex(armament.FireSequence, () => Math.Max(0, armament.FireFrame));
			}

			return;
		}

		if (altitude == 0)
			this.Play(this.info.Parked);
		// Takeoff and landing frames only exist for a few facings: they show only while the plane stands in the air,
		// climbing up to TakeoffHeight, or stopped above its landing cell and dropping from there.
		else if (!moving && altitude < this.info.TakeoffHeight.Length)
		{
			if (climb > 0)
				this.PlayVertical(this.info.Takeoff, altitude, this.info.TakeoffHeight.Length);
			else if (this.current != this.info.Takeoff)
			{
				if (this.current != this.info.Landing)
					this.landingHeight = altitude;

				this.PlayVertical(this.info.Landing, this.landingHeight - altitude, this.landingHeight);
			}
		}

		// WAngle grows counter-clockwise: a positive step is a left turn.
		else if (turn == 0)
			this.Play(this.info.Level);
		else
			this.Play(turn < 512 ? this.info.BankLeft : this.info.BankRight);
	}

	private void PlayVertical(string sequence, int done, int height)
	{
		this.vertical = height > 0 ? done * 1024 / height : 1024;

		if (this.current == sequence)
			return;

		this.current = sequence;
		var animation = this.body.DefaultAnimation;
		animation.PlayFetchIndex(sequence, () => Math.Min(animation.CurrentSequence.Length - 1, this.vertical * animation.CurrentSequence.Length / 1024));
	}

	private void Play(string sequence)
	{
		if (this.current == sequence)
			return;

		this.current = sequence;
		this.body.DefaultAnimation.PlayRepeating(sequence);
	}
}
