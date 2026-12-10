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

namespace OpenRA.Mods.OpenKrush.Mechanics.AI;

using Common.Traits;
using Misc.Traits;
using Oil.Traits;
using Production.Traits;
using Repairbays.Traits;
using Researching.Traits;
using Saboteurs.Traits;
using Technicians.Traits;

// The rules are composed from small mechanic templates, so the bot derives what an actor is good for
// from its traits instead of knowing actor names. Results are cached per ActorInfo.
public sealed class BotRoles
{
	[Flags]
	public enum Role
	{
		None = 0,
		MobileBase = 1 << 0,
		Derrick = 1 << 1,
		Tanker = 1 << 2,
		Technician = 1 << 3,
		Saboteur = 1 << 4,
		Combat = 1 << 5,
		Aircraft = 1 << 6,
		Building = 1 << 7,
		BaseCenter = 1 << 8,
		Defense = 1 << 9,
		ResearchLab = 1 << 10,
		PowerStation = 1 << 11,
		Drillrig = 1 << 12,
		RepairBay = 1 << 13,
		CashTrickler = 1 << 14,
		Superweapon = 1 << 15,
		UnitProducer = 1 << 16,
		Repairable = 1 << 17,
		OilProducer = 1 << 18,
		Irreplaceable = 1 << 19,
		DefenseUnlocker = 1 << 20,

		// What the bot researches first and fully before building copies of factories.
		Core = BaseCenter | UnitProducer | DefenseUnlocker
	}

	private readonly Dictionary<ActorInfo, Role> cache = new();
	private readonly HashSet<string> combatQueues;
	private readonly BuildableInfo[] derricks;
	private readonly BuildableInfo[] defenses;

	public BotRoles(Ruleset rules)
	{
		// Queues which produce something that fights: a building producing for one of them is a unit factory.
		this.combatQueues = rules.Actors.Values.Where(info => BotRoles.IsCombatUnit(info))
			.SelectMany(info => info.TraitInfoOrDefault<BuildableInfo>()?.Queue ?? Enumerable.Empty<string>())
			.ToHashSet();

		this.derricks = rules.Actors.Values.Where(info => info.HasTraitInfo<DeploysOnActorInfo>())
			.Select(info => info.TraitInfoOrDefault<BuildableInfo>())
			.Where(buildable => buildable != null)
			.ToArray();

		this.defenses = rules.Actors.Values.Where(info => info.HasTraitInfo<BuildingInfo>() && info.HasTraitInfo<AttackBaseInfo>())
			.Select(info => info.TraitInfoOrDefault<BuildableInfo>())
			.Where(buildable => buildable != null)
			.ToArray();
	}

	public Role Of(ActorInfo info)
	{
		if (this.cache.TryGetValue(info, out var role))
			return role;

		role = Role.None;

		if (info.HasTraitInfo<BaseBuildingInfo>() && info.HasTraitInfo<TransformsInfo>() && info.HasTraitInfo<MobileInfo>())
			role |= Role.MobileBase;

		if (info.HasTraitInfo<DeploysOnActorInfo>())
			role |= Role.Derrick;

		if (info.HasTraitInfo<TankerInfo>())
			role |= Role.Tanker;

		if (info.HasTraitInfo<TechnicianInfo>())
			role |= Role.Technician;

		if (info.HasTraitInfo<SaboteurInfo>())
			role |= Role.Saboteur;

		if (BotRoles.IsCombatUnit(info))
			role |= Role.Combat;

		if (info.HasTraitInfo<RepairableVehicleInfo>())
			role |= Role.Repairable;

		if (info.HasTraitInfo<AircraftInfo>())
			role |= Role.Aircraft;

		// Units nobody can produce, like the ones from tech bunkers, are lost for good once they die.
		if (BotRoles.IsCombatUnit(info) && info.TraitInfoOrDefault<BuildableInfo>() is null or TechLevelBuildableInfo { Level: < 0 })
			role |= Role.Irreplaceable;

		if (info.HasTraitInfo<BuildingInfo>())
		{
			role |= Role.Building;

			if (info.HasTraitInfo<BaseBuildingInfo>())
				role |= Role.BaseCenter;

			if (info.HasTraitInfo<AttackBaseInfo>())
				role |= Role.Defense;

			if (info.HasTraitInfo<ResearchesInfo>())
				role |= Role.ResearchLab;

			if (info.HasTraitInfo<PowerStationInfo>())
				role |= Role.PowerStation;

			if (info.HasTraitInfo<DrillrigInfo>())
				role |= Role.Drillrig;

			if (info.HasTraitInfo<RepairsVehiclesInfo>())
				role |= Role.RepairBay;

			if (info.HasTraitInfo<CashTricklerInfo>())
				role |= Role.CashTrickler;

			if (info.HasTraitInfo<AdvancedAirstrikePowerInfo>())
				role |= Role.Superweapon;

			if (info.TraitInfos<AdvancedProductionInfo>().Any(production => production.Produces.Any(this.combatQueues.Contains)))
				role |= Role.UnitProducer;

			if (this.ProducesDerricks(info))
				role |= Role.OilProducer;

			// Where towers need a building of their own, like the KKnD2 armory, instead of the headquarters.
			if (!info.HasTraitInfo<BaseBuildingInfo>() && this.UnlocksDefenses(info))
				role |= Role.DefenseUnlocker;
		}

		this.cache[info] = role;

		return role;
	}

	// Several factories may share the queue derricks are built in, but only the one providing the derrick's
	// prerequisite unlocks it.
	private bool ProducesDerricks(ActorInfo info)
	{
		var produces = info.TraitInfos<AdvancedProductionInfo>().SelectMany(production => production.Produces).ToHashSet();
		var provides = info.TraitInfos<ProvidesPrerequisiteInfo>().Select(prerequisite => prerequisite.Prerequisite ?? info.Name).ToHashSet();

		return this.derricks.Any(
			derrick => derrick.Queue.Any(produces.Contains)
				&& derrick.Prerequisites.Where(prerequisite => !prerequisite.StartsWith('~') && !prerequisite.StartsWith('!')).Any(provides.Contains)
		);
	}

	private bool UnlocksDefenses(ActorInfo info)
	{
		var provides = info.TraitInfos<ProvidesPrerequisiteInfo>().Select(prerequisite => prerequisite.Prerequisite ?? info.Name).ToHashSet();

		return this.defenses.Any(
			defense => defense.Prerequisites.Where(prerequisite => !prerequisite.StartsWith('~') && !prerequisite.StartsWith('!')).Any(provides.Contains)
		);
	}

	public bool Is(ActorInfo info, Role role)
	{
		return (this.Of(info) & role) == role;
	}

	public bool IsAny(ActorInfo info, Role role)
	{
		return (this.Of(info) & role) != 0;
	}

	private static bool IsCombatUnit(ActorInfo info)
	{
		if (!info.HasTraitInfo<AttackBaseInfo>() || info.HasTraitInfo<BuildingInfo>())
			return false;

		if (!info.HasTraitInfo<MobileInfo>() && !info.HasTraitInfo<AircraftInfo>())
			return false;

		// Support units may carry a weapon for self defense, but have a job of their own.
		return !info.HasTraitInfo<DeploysOnActorInfo>()
			&& !info.HasTraitInfo<TankerInfo>()
			&& !info.HasTraitInfo<TechnicianInfo>()
			&& !info.HasTraitInfo<SaboteurInfo>()
			&& !info.HasTraitInfo<BaseBuildingInfo>();
	}
}
