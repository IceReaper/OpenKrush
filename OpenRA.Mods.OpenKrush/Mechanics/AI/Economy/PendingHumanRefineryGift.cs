// SPDX-License-Identifier: GPL-3.0-or-later

using OpenRA.Mods.Common;
using OpenRA.Mods.Common.Traits;
using OpenRA.Primitives;

namespace OpenRA.Mods.OpenKrush.Mechanics.AI.Economy;

public sealed class PendingHumanRefineryGift
{
	private readonly Actor parent;

	private readonly FreeActorInfo info;

	private readonly Player owner;

	private bool executed;

	public PendingHumanRefineryGift(Actor parent, FreeActorInfo info)
	{
		this.parent = parent;
		this.info = info;
		owner = parent.Owner;
	}

	public void Execute(World world)
	{
		if (executed)
		{
			return;
		}
		executed = true;
		if (parent == null || parent.Disposed || parent.IsDead || !parent.IsInWorld || parent.Owner != owner)
		{
			return;
		}
		if (owner.IsBot)
		{
			PlayerResources playerResources = owner.PlayerActor.TraitOrDefault<PlayerResources>();
			ValuedInfo valuedInfo = world.Map.Rules.Actors[info.Actor].TraitInfoOrDefault<ValuedInfo>();
			if (playerResources != null && valuedInfo != null)
			{
				playerResources.GiveCash(AIOilPolicy.Refund(info.Actor, isBot: true, valuedInfo.Cost));
			}
		}
		else
		{
			world.CreateActor(info.Actor, new TypeDictionary
			{
				new ParentActorInit(parent),
				new LocationInit(parent.Location + info.SpawnOffset),
				new OwnerInit(parent.Owner),
				new FacingInit(info.Facing)
			});
		}
	}
}
