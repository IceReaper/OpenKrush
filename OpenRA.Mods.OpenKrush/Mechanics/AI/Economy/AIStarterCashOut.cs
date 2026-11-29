// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using OpenRA.Graphics;
using OpenRA.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.AI.Economy;

public sealed class AIStarterCashOut : IWorldLoaded
{
	private bool scheduled;

	public void WorldLoaded(World world, WorldRenderer wr)
	{
		if (scheduled)
		{
			return;
		}
		scheduled = true;
		List<Actor> list = new List<Actor>();
		foreach (Actor actor in world.Actors)
		{
			if (actor.Owner.IsBot && AIOilPolicy.IsOilVehicle(actor.Info.Name))
			{
				list.Add(actor);
			}
		}
		world.AddFrameEndTask(new OpeningOilRefund(list).Execute);
	}
}
