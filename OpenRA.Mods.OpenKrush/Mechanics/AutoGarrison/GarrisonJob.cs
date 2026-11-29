// SPDX-License-Identifier: GPL-3.0-or-later

using OpenRA.Activities;
using OpenRA.Mods.Common.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.AutoGarrison;

public sealed class GarrisonJob
{
	public Player Owner;

	public Actor Factory;

	public Actor Target;

	public Actor Unit;

	public AutoGarrisonQueue Queue;

	public ProductionItem Item;

	public string UnitType;

	public Activity Activity;

	public bool Repair;

	public CPos LastCell;

	public int LastMoveTick;

	public int DispatchTick;

	public int SpawnTick;

	public bool SpawnPending;
}
