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
using OpenRA.Traits;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc("Use asset provided armament offset.")]
public class OffsetsArmamentInfo : ArmamentInfo, Requires<WithSpriteBodyInfo>
{
	[Desc("Offset id to use per burst shot.")]
	public readonly int[] BurstOffsets = { 0 };

	public override object Create(ActorInitializer init)
	{
		return new OffsetsArmament(init.Self, this);
	}
}

public class OffsetsArmament : Armament
{
	private readonly OffsetsArmamentInfo info;
	private readonly WithSpriteBody wsb;
	private WithOffsetsSpriteTurret? turretBody;

	public OffsetsArmament(Actor self, OffsetsArmamentInfo info)
		: base(self, info)
	{
		this.info = info;
		this.wsb = self.TraitOrDefault<WithSpriteBody>();
	}

	protected override void Created(Actor self)
	{
		base.Created(self);

		// Muzzles render through CalculateMuzzleOffset, also in a killed actor's frozen picture: the actor is disposed by
		// then and its traits can no longer be queried.
		this.turretBody = self.TraitOrDefault<WithOffsetsSpriteTurret>();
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

		if (this.wsb.DefaultAnimation.CurrentSequence is not OffsetsSpriteSequence sequence)
			return offset;

		var wst = this.turretBody;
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
