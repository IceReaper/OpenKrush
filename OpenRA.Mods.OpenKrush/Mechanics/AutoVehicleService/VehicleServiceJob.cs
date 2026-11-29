// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using OpenRA.Mods.OpenKrush.Mechanics.Docking;
using OpenRA.Mods.OpenKrush.Mechanics.Docking.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.AutoVehicleService;

public sealed class VehicleServiceJob
{
	public Actor Unit;

	public Actor Bay;

	public Player Owner;

	public Dock Dock;

	public AutoServiceDocking Activity;

	public List<VehiclePlan> Plans;

	public CPos Origin;

	public CPos LastCell;

	public int StartTick;

	public int LastMotionTick;

	public int LastHealTick;

	public int LastHP;

	public bool Done;

	public bool Retry;

	public bool Stop;

	public DockingState LastState;

	internal Player alliedRepairProvider;

	internal Player RepairProvider()
	{
		return alliedRepairProvider ?? Owner;
	}
}
