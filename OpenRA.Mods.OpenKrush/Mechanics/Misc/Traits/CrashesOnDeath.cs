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
using JetBrains.Annotations;
using OpenRA.Traits;
using Primitives;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc("Hands the aircraft's flight velocity to the wreck it spawns on death, see PlaneWreck.")]
public class CrashesOnDeathInfo : TraitInfo<CrashesOnDeath>;

// KKnD2 (StartPlaneCrash) leaves the sprite velocity untouched, so the wreck keeps the plane's last heading and speed,
// including the slowdown near a goal or the standstill of a vertical landing.
public class CrashesOnDeath : ITick, IDeathActorInitModifier
{
	private WPos? lastPosition;
	private WVec velocity;

	void ITick.Tick(Actor self)
	{
		var position = self.CenterPosition;

		if (this.lastPosition is { } last)
			this.velocity = new(position.X - last.X, position.Y - last.Y, 0);

		this.lastPosition = position;
	}

	void IDeathActorInitModifier.ModifyDeathActorInit(Actor self, TypeDictionary init)
	{
		init.Add(new WreckVelocityInit(this.velocity));
	}
}

public class WreckVelocityInit : ValueActorInit<WVec>, ISingleInstanceInit
{
	public WreckVelocityInit(WVec value)
		: base(value)
	{
	}
}
