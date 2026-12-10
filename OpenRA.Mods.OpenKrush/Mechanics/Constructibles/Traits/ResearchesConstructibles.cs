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

using Common.Traits;
using JetBrains.Annotations;
using OpenRA.Traits;
using Researching;
using Researching.Traits;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
[Desc(
	"Researching this building unlocks constructible chassis and parts at their Level.",
	"In KKnD2 the machine shop unlocks chassis and options, the armory the turrets."
)]
public class ResearchesConstructiblesInfo : ConditionalTraitInfo
{
	private const string Prefix = "CONSTRUCTIBLE::";

	[ActorReference(typeof(ConstructibleChassisInfo))]
	[FieldLoader.Require]
	[Desc("The chassis whose designs this building unlocks parts for.")]
	public readonly string[] Actors = [];

	[Desc("Whether the chassis themselves are unlocked here.")]
	public readonly bool Chassis;

	[Desc("Kinds of parts unlocked here.")]
	public readonly ConstructiblePartKind[] Parts = [];

	public override object Create(ActorInitializer init)
	{
		return new ResearchesConstructibles(this);
	}

	public static string ChassisId(ActorInfo chassis)
	{
		return ResearchesConstructiblesInfo.Prefix + chassis.Name;
	}

	public static string PartId(ConstructiblePartInfo part)
	{
		return ResearchesConstructiblesInfo.Prefix + part.Id;
	}

	public static bool IsUnlocked(Player player, string id)
	{
		if (player.PlayerActor.TraitOrDefault<DeveloperMode>() is { AllTech: true })
			return true;

		return player.World.ActorsWithTrait<ResearchesConstructibles>()
			.Any(
				pair => pair.Actor.Owner == player
					&& !pair.Actor.IsDead
					&& !pair.Trait.IsTraitDisabled
					&& (pair.Actor.TraitOrDefault<Researchable>()?.IsResearched(id) ?? false)
			);
	}

	public static bool IsUnlocked(Player player, ConstructibleDesign design)
	{
		return ResearchesConstructiblesInfo.IsUnlocked(player, ResearchesConstructiblesInfo.ChassisId(design.Chassis))
			&& design.Parts.All(part => ResearchesConstructiblesInfo.IsUnlocked(player, ResearchesConstructiblesInfo.PartId(part)));
	}
}

public class ResearchesConstructibles : ConditionalTrait<ResearchesConstructiblesInfo>, IProvidesResearchables
{
	public ResearchesConstructibles(ResearchesConstructiblesInfo info)
		: base(info)
	{
	}

	public Dictionary<string, int> GetResearchables(Actor self)
	{
		var researchables = new Dictionary<string, int>();

		foreach (var chassis in this.Info.Actors.Select(name => self.World.Map.Rules.Actors[name]))
		{
			if (this.Info.Chassis)
				researchables[ResearchesConstructiblesInfo.ChassisId(chassis)] = chassis.TraitInfo<ConstructibleChassisInfo>().Level;

			foreach (var part in chassis.TraitInfos<ConstructiblePartInfo>().Where(part => this.Info.Parts.Contains(part.Kind)))
				researchables[ResearchesConstructiblesInfo.PartId(part)] = part.Level;
		}

		return researchables;
	}
}
