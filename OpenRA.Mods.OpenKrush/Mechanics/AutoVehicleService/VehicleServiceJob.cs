// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using OpenRA.Mods.OpenKrush.Mechanics.Docking;
using OpenRA.Mods.OpenKrush.Mechanics.Docking.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.AutoVehicleService;

public sealed class VehicleServiceJob
{
	public readonly Actor Unit;

	public Actor Bay;

	public readonly Player Owner;

	public Dock Dock;

	public AutoServiceDocking? Activity;

	public readonly List<VehiclePlan> Plans;

	public readonly CPos Origin;

	public CPos LastCell;

	public int StartTick;

	public int LastMotionTick;

	public int LastHealTick;

	public int LastHP;

	public bool Done;

	public bool Retry;

	public bool Stop;

	public DockingState LastState;

	private readonly Player? alliedRepairProvider;

	public VehicleServiceJob(Actor unit, Actor bay, Dock dock, List<VehiclePlan> plans)
	{
		Unit = unit;
		Owner = unit.Owner;
		Bay = bay;
		Dock = dock;
		Origin = unit.Location;
		Plans = plans;
		alliedRepairProvider = bay.Owner == Owner ? null : bay.Owner;
	}

	internal Player RepairProvider()
	{
		return alliedRepairProvider ?? Owner;
	}
}
