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

namespace OpenRA.Mods.OpenKrush.Mechanics.DataFromAssets.Traits;

using Common.Traits;
using Common.Traits.Render;
using Graphics;
using JetBrains.Annotations;
using LineOfFire;
using OpenRA.Graphics;
using OpenRA.Traits;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc("Use asset provided armament offset.")]
public class OffsetsArmamentInfo : ArmamentInfo, Requires<WithSpriteBodyInfo>
{
	[Desc("Offset id to use per burst shot.")]
	public readonly int[] BurstOffsets = { 0 };

	[Desc("Sequence whose frames fire the weapon, as in KKnD2: entering a frame fires one shot from each of its points",
		"of FirePoint. It is a turret sequence if the armament has a turret, else a body sequence.",
		"Weapon Burst then counts passes of this sequence. Empty fires on the reload timer.")]
	[SequenceReference]
	public readonly string FireSequence = "";

	[Desc("Point id of this weapon in FireSequence frames: 0 for the first weapon, 1 for a turret's second weapon.",
		"A second weapon has no passes of its own: it fires from the passes of the first weapon on the same turret.")]
	public readonly int FirePoint = 0;

	[Desc("Fires only from this height above the terrain on, like KKnD2 planes. Holding fire this way, rather than pausing",
		"the attack, keeps an attacking plane flying: a paused attack would keep it from taking off.")]
	public readonly WDist MinimumAltitude = WDist.Zero;

	public override object Create(ActorInitializer init)
	{
		return new OffsetsArmament(init.Self, this);
	}
}

public class OffsetsArmament : Armament
{
	// A shot from a point of a frame of FireSequence. The point already belongs to the facing the frame shows.
	private sealed class PointBarrel : Barrel
	{
		public WVec Point;
	}

	private readonly OffsetsArmamentInfo info;
	private readonly WithSpriteBody wsb;
	private readonly IFacing? facing;
	private Turreted? turreted;
	private WithOffsetsSpriteTurret[] turretBodies = [];
	private OffsetsArmament[] secondary = Array.Empty<OffsetsArmament>();
	private ISpriteSequence? fireSequence;
	private Target passTarget;
	private int passTick = -1;
	private int lastPassEnd = int.MinValue;

	// Muzzle overlays only know the barrels an armament has when it is created, so every point fires from this one.
	private readonly PointBarrel pointBarrel = new();

	public OffsetsArmament(Actor self, OffsetsArmamentInfo info)
		: base(self, info)
	{
		this.info = info;
		this.wsb = self.TraitOrDefault<WithSpriteBody>();
		this.facing = self.TraitOrDefault<IFacing>();

		if (this.IsFrameDriven)
		{
			this.pointBarrel.Offset = this.Barrels[0].Offset;
			this.pointBarrel.Yaw = this.Barrels[0].Yaw;
			this.Barrels[0] = this.pointBarrel;
		}
	}

	protected override void Created(Actor self)
	{
		base.Created(self);
		this.turreted = self.TraitsImplementing<Turreted>().FirstOrDefault(t => t.Name == this.Info.Turret);

		// Muzzles render through CalculateMuzzleOffset, also in a killed actor's frozen picture: the actor is disposed by
		// then and its traits can no longer be queried.
		this.turretBodies = self.TraitsImplementing<WithOffsetsSpriteTurret>().Where(t => t.Info.Turret == this.Info.Turret).ToArray();

		// KKnD2 turrets fire both weapons from one animation.
		if (this.info.FirePoint == 0)
		{
			this.secondary = self.TraitsImplementing<OffsetsArmament>()
				.Where(a => a != this && a.info.FirePoint != 0 && a.Info.Turret == this.Info.Turret && a.info.FireSequence == this.info.FireSequence)
				.ToArray();
		}
	}

	public string FireSequence => this.info.FireSequence;

	public bool IsFrameDriven => !string.IsNullOrEmpty(this.info.FireSequence);

	public bool InPass => this.passTick >= 0;

	// Between the passes of a burst, before the reload.
	public bool InBurst => this.Burst != this.Weapon.Burst;

	// The FireSequence frame the simulation is at; after a pass it stays on the last frame, which KKnD2 shows until
	// the next pass. -1 before the first pass.
	public int FireFrame { get; private set; } = -1;

	// KKnD2 steps attack animations in the simulation and fires on the frame a unit is at, so the frame is computed
	// here and the renderer only shows it.
	public override bool CheckFire(Actor self, IFacing facing, in Target target)
	{
		if (self.World.Map.DistanceAboveTerrain(self.CenterPosition) < this.info.MinimumAltitude)
			return false;

		if (!this.IsFrameDriven)
			return base.CheckFire(self, facing, target);

		if (this.info.FirePoint != 0 || this.InPass || !this.CanFire(self, target))
			return false;

		// A new engagement starts a fresh burst.
		if (self.World.WorldTick - this.lastPassEnd > this.Weapon.ReloadDelay)
			this.Burst = this.Weapon.Burst;

		this.passTarget = target;
		this.passTick = 0;
		this.FireFrame = -1;
		this.AdvancePass(self);

		return true;
	}

	protected override void Tick(Actor self)
	{
		base.Tick(self);

		if (!this.InPass)
			return;

		this.passTick++;
		this.AdvancePass(self);
	}

	private void AdvancePass(Actor self)
	{
		this.fireSequence ??= self.World.Map.Sequences.GetSequence(self.Trait<RenderSprites>().GetImage(self), this.info.FireSequence);
		var elapsed = this.passTick * self.World.Timestep;

		if (elapsed >= this.fireSequence.Length * this.fireSequence.Tick)
		{
			this.passTick = -1;
			this.lastPassEnd = self.World.WorldTick;
			this.UpdateBurst(self, this.passTarget);

			return;
		}

		var frame = elapsed / this.fireSequence.Tick;

		if (frame == this.FireFrame)
			return;

		this.FireFrame = frame;

		if (!this.passTarget.IsValidFor(self) || this.fireSequence is not OffsetsSpriteSequence sequence)
			return;

		var sprite = sequence.GetSprite(frame, this.turreted?.WorldOrientation.Yaw ?? this.facing?.Facing ?? WAngle.Zero);

		if (!sequence.EmbeddedOffsets.TryGetValue(sprite, out var points))
			return;

		// A turret sits on the mount point of the body frame.
		var mount = this.turreted != null ? this.BodyPoint(0) ?? WVec.Zero : WVec.Zero;

		this.FirePoints(self, points, mount, this.passTarget);

		foreach (var armament in this.secondary)
		{
			if (!armament.IsTraitDisabled)
				armament.FirePoints(self, points, mount, this.passTarget);
		}
	}

	private void FirePoints(Actor self, Offset[] points, WVec mount, in Target target)
	{
		foreach (var point in points.Where(point => point.Id == this.info.FirePoint))
		{
			this.pointBarrel.Point = mount + new WVec(point.X * 32, point.Y * 32, 0);
			this.FireBarrel(self, this.facing!, target, this.pointBarrel);
		}
	}

	private WVec? BodyPoint(int id)
	{
		if (this.wsb.DefaultAnimation.CurrentSequence is not OffsetsSpriteSequence sequence
			|| !sequence.EmbeddedOffsets.TryGetValue(this.wsb.DefaultAnimation.Image, out var points))
			return null;

		var point = points.FirstOrDefault(p => p.Id == id);

		return point == null ? null : new WVec(point.X * 32, point.Y * 32, 0);
	}

	// The first tick of the current streak of shots held back by something in the way, or -1.
	private ((CPos Self, CPos Target) Cells, Actor? Target, int Tick, bool Obstructed)? obstructionCache;

	public int ObstructedSince { get; private set; } = -1;

	public int LastObstructed { get; private set; } = -1;

	public Target ObstructedTarget { get; private set; }

	protected override bool CanFire(Actor self, in Target target)
	{
		if (!base.CanFire(self, target))
			return false;

		if (!this.IsObstructed(self, target))
		{
			this.ObstructedSince = -1;

			return true;
		}

		if (this.ObstructedSince == -1)
			this.ObstructedSince = self.World.WorldTick;

		this.LastObstructed = self.World.WorldTick;
		this.ObstructedTarget = target;

		return false;
	}

	// A unit waiting for a clear line checks it every tick its weapon is ready. While neither it nor the target
	// moved to another cell, the answer stays the same: check again only now and then. The target actor is part of
	// the key: a unit docked in a building shares its cell, but the building is never in the way of itself.
	private bool IsObstructed(Actor self, in Target target)
	{
		var map = self.World.Map;
		var cells = (map.CellContaining(self.CenterPosition), map.CellContaining(target.CenterPosition));

		var targetActor = target.Type == TargetType.Actor ? target.Actor : null;

		if (this.obstructionCache is { } cache
			&& cache.Cells == cells
			&& cache.Target == targetActor
			&& self.World.WorldTick - cache.Tick < 8)
			return cache.Obstructed;

		var obstructed = LineOfFire.IsObstructed(self, self.CenterPosition, target, this.Weapon);
		this.obstructionCache = (cells, targetActor, self.World.WorldTick, obstructed);

		return obstructed;
	}

	public void ResetObstruction()
	{
		this.ObstructedSince = -1;
		this.obstructionCache = null;
	}

	protected override WVec CalculateMuzzleOffset(Actor self, Barrel barrel)
	{
		var offset = base.CalculateMuzzleOffset(self, barrel);

		if (barrel is PointBarrel pointBarrel)
			return offset + pointBarrel.Point;

		if (this.wsb.DefaultAnimation.CurrentSequence is not OffsetsSpriteSequence sequence)
			return offset;

		// Constructibles carry one turret body per turret part, only the one of their design is enabled.
		var wst = this.turretBodies.FirstOrDefault(t => !t.IsTraitDisabled);
		var weaponPoint = this.info.BurstOffsets[(this.Weapon.Burst - this.Burst) % this.info.BurstOffsets.Length];

		var sprite = this.wsb.DefaultAnimation.Image;

		if (sequence.EmbeddedOffsets.ContainsKey(sprite))
		{
			var offsets = sequence.EmbeddedOffsets[sprite];
			var weaponOrTurretOffset = offsets.FirstOrDefault(p => p.Id == (wst == null ? weaponPoint : 0));

			if (weaponOrTurretOffset != null)
				offset = new(offset.X + weaponOrTurretOffset.X * 32, offset.Y + weaponOrTurretOffset.Y * 32, offset.Z);
		}

		if (wst?.DefaultAnimation.CurrentSequence is not OffsetsSpriteSequence turretSequence)
			return offset;

		sprite = wst.DefaultAnimation.Image;

		if (!turretSequence.EmbeddedOffsets.ContainsKey(sprite))
			return offset;

		var turretOffsets = turretSequence.EmbeddedOffsets[sprite];
		var weaponOffset = turretOffsets.FirstOrDefault(p => p.Id == weaponPoint);

		if (weaponOffset != null)
			offset = new(offset.X + weaponOffset.X * 32, offset.Y + weaponOffset.Y * 32, offset.Z);

		return offset;
	}
}
