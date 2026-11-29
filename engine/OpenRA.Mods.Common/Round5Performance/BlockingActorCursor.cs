// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Common.Round5Performance;

public struct BlockingActorCursor : IDisposable
{
	private ActorMap.CellActorCursor cursor;

	private IEnumerator<Actor> fallback;

	private bool fast;

	public Actor Current
	{
		get
		{
			if (!fast)
			{
				return fallback.Current;
			}
			return cursor.Current;
		}
	}

	public BlockingActorCursor(IActorMap map, CPos cell)
	{
		ActorMap actorMap = map as ActorMap;
		fast = actorMap != null;
		cursor = (fast ? ActorMap.CellActorCursor.Create(actorMap, cell) : default(ActorMap.CellActorCursor));
		fallback = (fast ? null : map.GetActorsAt(cell).GetEnumerator());
	}

	public bool MoveNext()
	{
		if (!fast)
		{
			return fallback.MoveNext();
		}
		return cursor.MoveNext();
	}

	public void Dispose()
	{
		if (fallback != null)
		{
			fallback.Dispose();
		}
	}
}
