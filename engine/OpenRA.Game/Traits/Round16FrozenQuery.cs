// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;

namespace OpenRA.Traits;

public sealed class Round16FrozenQuery : IDisposable
{
	internal readonly List<uint> Ids = new List<uint>();

	internal readonly HashSet<uint> Seen = new HashSet<uint>();

	internal FrozenActorLayer Layer;

	public int Count => Ids.Count;

	public FrozenActor At(int index, WPos origin, WDist radius)
	{
		FrozenActor frozenActor = Layer.FromID(Ids[index]);
		if (frozenActor == null || !frozenActor.IsValid || !frozenActor.Visible || (frozenActor.CenterPosition - origin).HorizontalLengthSquared > radius.LengthSquared)
		{
			return null;
		}
		return frozenActor;
	}

	public void Dispose()
	{
		FrozenActorLayer layer = Layer;
		if (layer != null)
		{
			Layer = null;
			Ids.Clear();
			Seen.Clear();
			layer.Round16ReturnQuery(this);
		}
	}
}
