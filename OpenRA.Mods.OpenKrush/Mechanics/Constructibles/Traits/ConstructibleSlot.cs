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

namespace OpenRA.Mods.OpenKrush.Mechanics.Constructibles.Traits;

using JetBrains.Annotations;
using OpenRA.Traits;

// Production queues only know actor types, so a design is stored in a slot actor which is queued in its place.
// KKnD2 has 10 such slots per faction as well.
[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc(
	"A placeholder actor in a ConstructibleProductionQueue holding one player design, see ConstructibleDesigns.",
	"It is never spawned: the queue builds the design's chassis instead."
)]
public class ConstructibleSlotInfo : TraitInfo<ConstructibleSlot>
{
	[ActorReference(typeof(ConstructibleChassisInfo))]
	[FieldLoader.Require]
	[Desc("The chassis a design in this slot can use.")]
	public readonly string[] Chassis = [];
}

public class ConstructibleSlot
{
}
