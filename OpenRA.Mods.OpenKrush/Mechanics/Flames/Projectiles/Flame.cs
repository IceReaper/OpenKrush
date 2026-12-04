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

namespace OpenRA.Mods.OpenKrush.Mechanics.Flames.Projectiles;

using Common;
using Common.Graphics;
using Common.Traits;
using GameRules;
using JetBrains.Annotations;
using OpenRA.Graphics;
using Traits;

// In KKnD, a flame flies to the spot it was aimed at and vanishes there without exploding. It burns the first
// enemy it touches on the way, or any building, even an own one, and dies with that hit. Friendly units in the
// way are passed through.
[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc("A flame which flies to the target position and hits the first enemy or building it touches.")]
public class FlameInfo : IProjectileInfo
{
	[Desc("Distance travelled per tick.")]
	public readonly WDist Speed = new(64);

	[Desc("How close to an actor's hit shape the flame has to come to touch it.")]
	public readonly WDist TouchRadius = new(128);

	[Desc("Image to display.")]
	public readonly string? Image;

	[SequenceReference(nameof(FlameInfo.Image), allowNullImage: true)]
	[Desc("Sequence of Image to loop during the flight.")]
	public readonly string Sequence = "idle";

	[PaletteReference]
	[Desc("Palette to render Image with.")]
	public readonly string Palette = "effect";

	[Desc("Whether walls stop the flame.")]
	public readonly bool Blockable = true;

	public IProjectile Create(ProjectileArgs args)
	{
		return new Flame(args, this);
	}

	public bool IsBlockable()
	{
		return this.Blockable;
	}
}

public class Flame : IProjectile
{
	private readonly ProjectileArgs args;
	private readonly FlameInfo info;
	private readonly Animation? animation;
	private readonly WVec step;
	private readonly int flightTicks;

	private WPos position;
	private int ticks;

	public Flame(ProjectileArgs args, FlameInfo info)
	{
		this.args = args;
		this.info = info;
		this.position = args.Source;

		var direction = args.PassiveTarget - args.Source;
		this.flightTicks = Math.Max(direction.Length / info.Speed.Length, 1);
		this.step = direction / this.flightTicks;

		if (info.Image == null)
			return;

		this.animation = new(args.SourceActor.World, info.Image, () => direction.Yaw);
		this.animation.PlayRepeating(info.Sequence);
	}

	public void Tick(World world)
	{
		this.animation?.Tick();

		var lastPosition = this.position;
		this.position = this.ticks + 1 == this.flightTicks ? this.args.PassiveTarget : this.position + this.step;

		var blocked = false;

		if (this.info.Blockable
			&& BlocksProjectiles.AnyBlockingActorsBetween(
				world,
				this.args.SourceActor.Owner,
				lastPosition,
				this.position,
				new(1),
				out var blockedAt,
				this.args.SourceActor
			))
		{
			blocked = true;
			this.position = blockedAt;
		}

		var victim = this.FindVictim(world);

		if (victim != null)
			this.args.Weapon.Impact(Target.FromActor(victim), new WarheadArgs(this.args) { ImpactPosition = this.position });

		if (victim != null || blocked || ++this.ticks >= this.flightTicks)
			world.AddFrameEndTask(w => w.Remove(this));
	}

	private Actor? FindVictim(World world)
	{
		var source = this.args.SourceActor;

		foreach (var actor in world.FindActorsOnCircle(this.position, this.info.TouchRadius))
		{
			// Without Health there is nothing to burn, which also keeps oil patches from catching fire.
			if (actor == source || actor.IsDead || !actor.Info.HasTraitInfo<HealthInfo>())
				continue;

			// A force attack on an own unit burns that unit, but not the others in the way.
			var targeted = this.args.GuidedTarget.Type == TargetType.Actor && this.args.GuidedTarget.Actor == actor;

			if (!targeted && source.Owner.RelationshipWith(actor.Owner) == PlayerRelationship.Ally && !actor.Info.HasTraitInfo<BuildingInfo>())
				continue;

			// KKnD collides sprites on screen: the flame's height above ground does not matter.
			var position = new WPos(this.position.X, this.position.Y, actor.CenterPosition.Z);

			var touches = actor.EnabledTargetablePositions.OfType<HitShape>()
				.Any(shape => shape.DistanceFromEdge(actor, position) <= this.info.TouchRadius);

			if (touches)
				return actor;
		}

		return null;
	}

	public IEnumerable<IRenderable> Render(WorldRenderer worldRenderer)
	{
		if (this.animation == null || this.args.SourceActor.World.FogObscures(this.position))
			return [];

		return this.animation.Render(this.position, worldRenderer.Palette(this.info.Palette));
	}
}
