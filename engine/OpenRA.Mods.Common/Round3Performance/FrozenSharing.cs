// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.CompilerServices;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Common.Round3Performance;

public sealed class FrozenSharing
{

	private static readonly ConditionalWeakTable<Actor, FrozenSharing> cache = new ConditionalWeakTable<Actor, FrozenSharing>();

	private int version = -1;

	private bool eligible;

	private static FrozenSharing Create(Actor actor)
	{
		return new FrozenSharing();
	}

	public static bool CanShare(Actor actor)
	{
		FrozenSharing value = cache.GetValue(actor, Create);
		if (value.version != actor.TraitQueryVersion)
		{
			bool flag = actor.EffectiveOwner == null && actor.OccupiesSpace != null && actor.OccupiesSpace.GetType() == typeof(Building);
			ITargetable[] targetables = actor.Targetables;
			for (int i = 0; i < targetables.Length; i++)
			{
				if (targetables[i].GetType() != typeof(Targetable))
				{
					flag = false;
				}
			}
			foreach (ITargetablePositions item in actor.TraitsImplementing<ITargetablePositions>())
			{
				if (item.GetType() != typeof(HitShape))
				{
					flag = false;
				}
			}
			foreach (ITargetableCells item2 in actor.TraitsImplementing<ITargetableCells>())
			{
				if (item2.GetType() != typeof(Building))
				{
					flag = false;
				}
			}
			foreach (IVisibilityModifier item3 in actor.TraitsImplementing<IVisibilityModifier>())
			{
				if (item3.GetType() != typeof(FrozenUnderFog))
				{
					flag = false;
				}
			}
			foreach (IDefaultVisibility item4 in actor.TraitsImplementing<IDefaultVisibility>())
			{
				if (item4.GetType() != typeof(FrozenUnderFog))
				{
					flag = false;
				}
			}
			foreach (IHealth item5 in actor.TraitsImplementing<IHealth>())
			{
				if (item5.GetType() != typeof(Health))
				{
					flag = false;
				}
			}
			foreach (ITooltip item6 in actor.TraitsImplementing<ITooltip>())
			{
				if (item6.GetType() != typeof(Tooltip))
				{
					flag = false;
				}
			}
			value.eligible = flag;
			value.version = actor.TraitQueryVersion;
		}
		return value.eligible;
	}
}
