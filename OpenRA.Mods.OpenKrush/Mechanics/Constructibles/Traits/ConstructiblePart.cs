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

public enum ConstructiblePartKind
{
	Turret,
	Option
}

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc(
	"A turret or option a constructible can be designed with, identified by the trait instance name.",
	"Put all of them on the faction's constructible base actor, the chassis inherit them.",
	"The part's effects are the traits which require its condition."
)]
public class ConstructiblePartInfo : TraitInfo<ConstructiblePart>
{
	[Desc("A design has exactly one turret and any number of options.")]
	public readonly ConstructiblePartKind Kind = ConstructiblePartKind.Turret;

	[FluentReference]
	[Desc("Name shown in the designer.")]
	public readonly string Name = "";

	[Desc("Points the part takes from the chassis capacity.")]
	public readonly int Points;

	[Desc("Added to the cost of the design.")]
	public readonly int Cost;

	[Desc("Added to the build duration of the design.")]
	public readonly int BuildDuration;

	[GrantedConditionReference]
	[FieldLoader.Require]
	[Desc("Condition granted to a constructible built with this part.")]
	public readonly string Condition = "";

	[Desc("Tech level of the researching building which unlocks the part, see ResearchesConstructibles.")]
	public readonly int Level;

	[Desc("Sequence of the turret's half of the slot icon, on the image of the chassis. Each half is 24x48.")]
	public readonly string? Icon;

	[Desc("Sequence of the part's button symbol in the designer, on the image of the chassis.")]
	public readonly string? DesignerIcon;

	public string Id => this.InstanceName;
}

public class ConstructiblePart
{
}
