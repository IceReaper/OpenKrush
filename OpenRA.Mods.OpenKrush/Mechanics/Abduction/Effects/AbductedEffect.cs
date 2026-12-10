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

namespace OpenRA.Mods.OpenKrush.Mechanics.Abduction.Effects;

using OpenRA.Effects;
using Graphics;
using Traits;

// The abducted actor's sprite accelerates up towards the abductor and drifts below it; it follows the abductor if it
// moves, and vanishes with it.
public sealed class AbductedEffect : IEffect
{
	private readonly Actor abductor;
	private readonly AbductorInfo info;
	private readonly Animation animation;
	private readonly WPos start;
	private readonly int duration;
	private readonly Action arrived;
	private WPos position;
	private int ticks;

	public AbductedEffect(Actor abductor, WPos start, AbductorInfo info, int duration, Action arrived)
	{
		this.abductor = abductor;
		this.info = info;
		this.start = start;
		this.position = start;
		this.duration = duration;
		this.arrived = arrived;
		this.animation = new(abductor.World, info.Image);
		this.animation.PlayRepeating(info.Sequence);
	}

	public void Tick(World world)
	{
		this.animation.Tick();

		if (++this.ticks >= this.duration || !this.abductor.IsInWorld)
		{
			world.AddFrameEndTask(w => w.Remove(this));

			if (this.abductor.IsInWorld)
				this.arrived();

			return;
		}

		var top = this.abductor.CenterPosition - new WVec(0, 0, this.info.ArrivalDepth.Length);
		var progress = this.ticks * this.ticks;
		var square = this.duration * this.duration;

		this.position = new(
			this.start.X + (top.X - this.start.X) * this.ticks / this.duration,
			this.start.Y + (top.Y - this.start.Y) * this.ticks / this.duration,
			this.start.Z + (top.Z - this.start.Z) * progress / square
		);
	}

	public IEnumerable<IRenderable> Render(WorldRenderer wr)
	{
		if (wr.World.FogObscures(this.position))
			return [];

		var palette = this.info.Palette != null ? wr.Palette(this.info.Palette) : null;

		// Drawn over the abduction beam, which sorts just below the abductor's body.
		var zOffset = this.abductor.CenterPosition.Z - this.position.Z - 1;

		return this.animation.Render(this.position, WVec.Zero, zOffset, palette);
	}
}
