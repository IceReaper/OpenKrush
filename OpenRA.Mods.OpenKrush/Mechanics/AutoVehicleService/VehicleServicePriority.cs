// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using OpenRA.Mods.Common.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.AutoVehicleService;

public sealed class VehicleServicePriority : IComparer<Actor>
{
	public int Compare(Actor? first, Actor? second)
	{
		if (first == second)
		{
			return 0;
		}
		if (first == null)
			return -1;
		if (second == null)
			return 1;

		Health health = first.TraitOrDefault<Health>();
		Health health2 = second.TraitOrDefault<Health>();
		long num = (long)health.HP * (long)health2.MaxHP;
		long num2 = (long)health2.HP * (long)health.MaxHP;
		if (num < num2)
		{
			return -1;
		}
		if (num > num2)
		{
			return 1;
		}
		return first.ActorID.CompareTo(second.ActorID);
	}
}
