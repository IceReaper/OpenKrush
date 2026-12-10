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

namespace OpenRA.Mods.OpenKrush.Mechanics.Abduction.Traits;

using JetBrains.Annotations;
using OpenRA.Traits;

public enum AbductionOutcome
{
	None,
	KillAbductor,
	HealAbductor
}

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc("Actor can be abducted by an Abductor.")]
public class AbductableInfo : TraitInfo<Abductable>
{
	[Desc("What happens to the abductor once this actor arrives.")]
	public readonly AbductionOutcome Outcome = AbductionOutcome.None;
}

public class Abductable;
