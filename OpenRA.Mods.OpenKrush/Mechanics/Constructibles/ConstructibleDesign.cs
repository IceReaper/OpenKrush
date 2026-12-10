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

namespace OpenRA.Mods.OpenKrush.Mechanics.Constructibles;

using Common.Traits;
using Traits;

// A chassis with one turret and any options. As in KKnD2, the only restriction is the point capacity of the chassis,
// and cost and build duration are plain sums of all parts.
public sealed class ConstructibleDesign
{
	public readonly ActorInfo Chassis;
	public readonly ConstructibleChassisInfo ChassisInfo;
	public readonly ConstructiblePartInfo Turret;
	public readonly ConstructiblePartInfo[] Options;

	private ConstructibleDesign(ActorInfo chassis, ConstructiblePartInfo turret, ConstructiblePartInfo[] options)
	{
		this.Chassis = chassis;
		this.ChassisInfo = chassis.TraitInfo<ConstructibleChassisInfo>();
		this.Turret = turret;
		this.Options = options;
	}

	public IEnumerable<ConstructiblePartInfo> Parts => this.Options.Prepend(this.Turret);

	public int Points => this.Parts.Sum(part => part.Points);

	public int Cost => (this.Chassis.TraitInfoOrDefault<ValuedInfo>()?.Cost ?? 0) + this.Parts.Sum(part => part.Cost);

	public int BuildDuration => this.ChassisInfo.BuildDuration + this.Parts.Sum(part => part.BuildDuration);

	public static ConstructibleDesign? Create(ActorInfo chassis, string turret, IEnumerable<string> options)
	{
		if (chassis.TraitInfoOrDefault<ConstructibleChassisInfo>() is not { } chassisInfo)
			return null;

		var parts = chassis.TraitInfos<ConstructiblePartInfo>().ToDictionary(part => part.Id);
		var optionIds = options.Distinct().ToArray();

		if (!parts.TryGetValue(turret, out var turretInfo) || turretInfo.Kind != ConstructiblePartKind.Turret)
			return null;

		if (optionIds.Any(id => !parts.TryGetValue(id, out var option) || option.Kind != ConstructiblePartKind.Option))
			return null;

		var design = new ConstructibleDesign(chassis, turretInfo, optionIds.Select(id => parts[id]).ToArray());

		return design.Points > chassisInfo.Points ? null : design;
	}

	// Format: chassis:turret,option,option
	public static ConstructibleDesign? Parse(Ruleset rules, string value)
	{
		var separator = value.IndexOf(':');

		if (separator < 0 || !rules.Actors.TryGetValue(value[..separator], out var chassis))
			return null;

		var parts = value[(separator + 1)..].Split(',', StringSplitOptions.RemoveEmptyEntries);

		return parts.Length == 0 ? null : ConstructibleDesign.Create(chassis, parts[0], parts.Skip(1));
	}

	public override string ToString()
	{
		return $"{this.Chassis.Name}:{string.Join(',', this.Parts.Select(part => part.Id))}";
	}
}
