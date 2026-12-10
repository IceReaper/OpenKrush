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

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc(
	"A constructible chassis: the unit a design is built as.",
	"Its own cost is the Valued cost, the parts of the design add theirs."
)]
public class ConstructibleChassisInfo : TraitInfo
{
	[FluentReference]
	[Desc("Name shown in the designer.")]
	public readonly string Name = "";

	[Desc("Points available for the turret and options.")]
	public readonly int Points;

	[Desc("Build duration of the chassis, the parts of the design add theirs.")]
	public readonly int BuildDuration;

	[Desc("Tech level of the researching building which unlocks the chassis, see ResearchesConstructibles.")]
	public readonly int Level;

	[Desc("Sequence of the chassis' half of the slot icon, on its own image. Each half is 24x48.")]
	public readonly string Icon = "icon";

	[Desc("Sequence of the chassis' button symbol in the designer, on its own image.")]
	public readonly string DesignerIcon = "designer";

	public override object Create(ActorInitializer init)
	{
		return new ConstructibleChassis(init, this);
	}
}

// As in KKnD2, a constructible is named after its chassis and turret, like "Huge LTA".
public class ConstructibleChassis : INotifyCreated, ITooltip, IDisabledTrait
{
	public readonly ConstructiblePartInfo[] Parts;
	private readonly Actor self;
	private readonly NameTooltipInfo? tooltip;

	public ConstructibleChassis(ActorInitializer init, ConstructibleChassisInfo info)
	{
		var ids = init.GetValue<ConstructibleInit, string[]>([]);
		var parts = init.Self.Info.TraitInfos<ConstructiblePartInfo>();

		this.self = init.Self;
		this.Parts = ids.Select(id => parts.First(part => part.Id == id)).ToArray();

		if (this.Parts.FirstOrDefault(part => part.Kind == ConstructiblePartKind.Turret) is { } turret)
			this.tooltip = new($"{FluentProvider.GetMessage(info.Name)} {FluentProvider.GetMessage(turret.Name)}");
	}

	ITooltipInfo ITooltip.TooltipInfo => this.tooltip!;

	Player ITooltip.Owner => this.self.Owner;

	bool IDisabledTrait.IsTraitDisabled => this.tooltip == null;

	private sealed class NameTooltipInfo : ITooltipInfo
	{
		private readonly string name;

		public NameTooltipInfo(string name)
		{
			this.name = name;
		}

		public bool IsOwnerRowVisible => true;

		public string TooltipForPlayerStance(PlayerRelationship stance)
		{
			return this.name;
		}
	}

	void INotifyCreated.Created(Actor self)
	{
		foreach (var part in this.Parts)
			self.GrantCondition(part.Condition);
	}
}

[Desc("The parts a constructible is built with, see ConstructiblePart.")]
public class ConstructibleInit : ValueActorInit<string[]>, ISingleInstanceInit
{
	public ConstructibleInit(string[] value)
		: base(value)
	{
	}
}
