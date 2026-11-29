// SPDX-License-Identifier: GPL-3.0-or-later

using OpenRA.Mods.OpenKrush.Mechanics.Docking.Activities;
using OpenRA.Mods.OpenKrush.Mechanics.Docking.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.AutoVehicleService;

public sealed class AutoServiceDocking : OpenRA.Mods.OpenKrush.Mechanics.Docking.Activities.Docking
{
	private readonly VehicleServiceManager manager;

	private readonly VehicleServiceJob job;

	public AutoServiceDocking(Actor unit, Actor bay, Dock dock, VehicleServiceManager manager, VehicleServiceJob job)
		: base(unit, bay, dock)
	{
		this.manager = manager;
		this.job = job;
	}

	public override bool Tick(Actor self)
	{
		bool flag = base.Tick(self);
		if (flag)
		{
			manager.DockFinished(job);
		}
		return flag;
	}
}
