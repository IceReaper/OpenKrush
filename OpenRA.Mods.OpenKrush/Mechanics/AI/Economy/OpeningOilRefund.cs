// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using OpenRA.Mods.Common.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.AI.Economy;

public sealed class OpeningOilRefund
{
	private readonly List<Actor> opening;

	private bool executed;

	public OpeningOilRefund(List<Actor> opening)
	{
		this.opening = opening;
	}

	public void Execute(World world)
	{
		if (executed)
		{
			return;
		}
		executed = true;
		foreach (Actor item in opening)
		{
			if (!item.Disposed && !item.IsDead && item.IsInWorld && item.Owner.IsBot && AIOilPolicy.IsOilVehicle(item.Info.Name))
			{
				PlayerResources playerResources = item.Owner.PlayerActor.TraitOrDefault<PlayerResources>();
				if (playerResources != null)
				{
					ValuedInfo valuedInfo = item.Info.TraitInfoOrDefault<ValuedInfo>();
					int num = AIOilPolicy.Refund(item.Info.Name, isBot: true, valuedInfo?.Cost ?? 0);
					playerResources.GiveCash(num);
					item.Dispose();
				}
			}
		}
	}
}
