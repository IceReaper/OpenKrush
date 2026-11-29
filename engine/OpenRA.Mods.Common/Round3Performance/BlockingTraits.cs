// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Common.Round3Performance;

public sealed class BlockingTraits
{

	private static readonly ConditionalWeakTable<Actor, BlockingTraits> cache = new ConditionalWeakTable<Actor, BlockingTraits>();

	private int version = -1;

	public ICrushable[] Crushable;

	public bool HasTemporaryBlocker;

	private bool nativeCrushables;

	private byte round15NotificationKind;

	private int round15NotificationVersion;

	private INotifyBlockingMove round15NativeNotifier;

	private static BlockingTraits Create(Actor actor)
	{
		return new BlockingTraits();
	}

	public static BlockingTraits For(Actor actor)
	{
		BlockingTraits blockingTraits = actor.Round5BlockingMetadata as BlockingTraits;
		if (blockingTraits == null)
		{
			blockingTraits = new BlockingTraits();
			blockingTraits.version = -1;
			actor.Round5BlockingMetadata = blockingTraits;
		}
		if (blockingTraits.version != actor.TraitQueryVersion)
		{
			blockingTraits.Crushable = actor.TraitsImplementing<ICrushable>().ToArray();
			blockingTraits.HasTemporaryBlocker = actor.World.RulesContainTemporaryBlocker && actor.TraitOrDefault<ITemporaryBlocker>() != null;
			blockingTraits.nativeCrushables = true;
			ICrushable[] crushable = blockingTraits.Crushable;
			foreach (ICrushable crushable2 in crushable)
			{
				if (crushable2.GetType().FullName != "OpenRA.Mods.Common.Traits.Crushable" || crushable2.GetType().Assembly != typeof(Mobile).Assembly)
				{
					blockingTraits.nativeCrushables = false;
				}
			}
			blockingTraits.version = actor.TraitQueryVersion;
		}
		return blockingTraits;
	}

	public IEnumerable<ICrushable> Crushables(Actor actor)
	{
		if (!nativeCrushables)
		{
			return actor.TraitsImplementing<ICrushable>();
		}
		return Crushable;
	}

	public bool UsesNativeCrushables()
	{
		return nativeCrushables;
	}

	internal static void Round15Notify(Actor blocker, Actor mover)
	{
		BlockingTraits blockingTraits = For(blocker);
		int traitQueryVersion = blocker.TraitQueryVersion;
		if (blockingTraits.round15NotificationKind == 0 || blockingTraits.round15NotificationVersion != traitQueryVersion)
		{
			blockingTraits.Round15ClassifyNotifier(blocker, traitQueryVersion);
		}
		if (blockingTraits.round15NotificationKind == 2)
		{
			blockingTraits.round15NativeNotifier.OnNotifyBlockingMove(blocker, mover);
		}
		else
		{
			if (blockingTraits.round15NotificationKind != 3)
			{
				return;
			}
			foreach (INotifyBlockingMove item in blocker.TraitsImplementing<INotifyBlockingMove>())
			{
				item.OnNotifyBlockingMove(blocker, mover);
			}
		}
	}

	private void Round15ClassifyNotifier(Actor blocker, int version)
	{
		round15NativeNotifier = null;
		round15NotificationVersion = version;
		round15NotificationKind = 1;
		foreach (INotifyBlockingMove item in blocker.TraitsImplementing<INotifyBlockingMove>())
		{
			if (round15NativeNotifier != null || item.GetType() != typeof(Mobile))
			{
				round15NotificationKind = 3;
				round15NativeNotifier = null;
				break;
			}
			round15NotificationKind = 2;
			round15NativeNotifier = item;
		}
	}
}
