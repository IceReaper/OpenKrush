// SPDX-License-Identifier: GPL-3.0-or-later

using OpenRA.Activities;
using OpenRA.Mods.Common.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.AutoGarrison;

public sealed class GarrisonJob
{
	public readonly Player Owner;

	public readonly Actor Factory;

	public Actor? Target;

	public Actor? Unit;

	public readonly AutoGarrisonQueue Queue;

	public ProductionItem? Item;

	public readonly string UnitType;

	public Activity? Activity;

	public bool Repair;

	public CPos LastCell;

	public int LastMoveTick;

	public int DispatchTick;

	public int SpawnTick;

	public bool SpawnPending;

	public GarrisonJob(Player owner, Actor factory, AutoGarrisonQueue queue, ProductionItem? item, string unitType)
	{
		Owner = owner;
		Factory = factory;
		Queue = queue;
		Item = item;
		UnitType = unitType;
	}
}
