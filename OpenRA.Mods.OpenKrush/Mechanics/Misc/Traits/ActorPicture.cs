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

using Effects;
using Graphics;

// An actor's picture, frozen as it was when the actor left the world. It is taken on the first render: the actor has
// left the world by then, but its render traits still hold the animations as they were.
public sealed class ActorPicture : IEffect
{
	private readonly Actor actor;
	private int remaining;
	private IRenderable[]? picture;

	public ActorPicture(Actor actor, int duration)
	{
		this.actor = actor;
		this.remaining = duration;
	}

	public void Tick(World world)
	{
		if (--this.remaining <= 0)
			world.AddFrameEndTask(w => w.Remove(this));
	}

	public IEnumerable<IRenderable> Render(WorldRenderer wr)
	{
		this.picture ??= this.actor.Render(wr).ToArray();

		return wr.World.FogObscures(this.actor.CenterPosition) ? [] : this.picture;
	}
}
