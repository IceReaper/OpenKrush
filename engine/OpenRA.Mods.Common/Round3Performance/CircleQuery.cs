// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections;
using System.Collections.Generic;
using OpenRA.Mods.Common.Traits;

namespace OpenRA.Mods.Common.Round3Performance;

public sealed class CircleQuery : IEnumerable<Actor>, IEnumerable
{
	private readonly ActorMap map;

	private readonly WPos origin;

	private readonly WDist radius;

	public CircleQuery(ActorMap map, WPos origin, WDist radius)
	{
		this.map = map;
		this.origin = origin;
		this.radius = radius;
	}

	public IEnumerator<Actor> GetEnumerator()
	{
		return new CircleEnumerator(map, origin, radius);
	}

	IEnumerator IEnumerable.GetEnumerator()
	{
		return GetEnumerator();
	}
}
