// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using OpenRA.Mods.OpenKrush.Mechanics.Researching.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.OpenKrush.Mechanics.Researching;

public sealed class ResearchLifecycle : ITick, INotifyPlayerDisconnected
{
	private readonly World world;

	private readonly HashSet<Player> disconnected = new HashSet<Player>();

	public ResearchLifecycle(World world)
	{
		this.world = world;
	}

	public bool IsDisconnected(Player p)
	{
		return disconnected.Contains(p);
	}

	void INotifyPlayerDisconnected.PlayerDisconnected(Actor self, Player player)
	{
		disconnected.Add(player);
		Sweep();
	}

	void ITick.Tick(Actor self)
	{
		Sweep();
	}

	private void Sweep()
	{
		foreach (Actor item in world.ActorsHavingTrait<Researches>())
		{
			ResearchCleanup.Validate(item, item.TraitOrDefault<Researches>());
		}
		foreach (Actor item2 in world.ActorsHavingTrait<Researchable>())
		{
			ResearchCleanup.Prune(item2);
		}
	}
}
