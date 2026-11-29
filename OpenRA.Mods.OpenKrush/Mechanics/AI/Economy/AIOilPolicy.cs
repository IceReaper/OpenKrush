// SPDX-License-Identifier: GPL-3.0-or-later

using System;

namespace OpenRA.Mods.OpenKrush.Mechanics.AI.Economy;

public static class AIOilPolicy
{
	public static bool IsOilVehicle(string name)
	{
		switch (name)
		{
		default:
			return name == "evolved_vehicle_oiltanker";
		case "survivors_vehicle_derrick":
		case "evolved_vehicle_derrick":
		case "survivors_vehicle_oiltanker":
			return true;
		}
	}

	public static int Refund(string name, bool isBot, int cost)
	{
		if (!isBot || !IsOilVehicle(name))
		{
			return 0;
		}
		return Math.Max(0, cost);
	}

	public static bool CanGift(Actor parent)
	{
		if (parent != null && !parent.Disposed && !parent.IsDead && parent.IsInWorld)
		{
			return !parent.Owner.IsBot;
		}
		return false;
	}
}
