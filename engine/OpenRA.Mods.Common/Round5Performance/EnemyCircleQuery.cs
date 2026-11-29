// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections;
using System.Collections.Generic;
using OpenRA.Mods.Common.Traits;

namespace OpenRA.Mods.Common.Round5Performance;

public sealed class EnemyCircleQuery : IEnumerable<Actor>, IEnumerable
{
	private readonly ActorMap map;

	private readonly Actor attacker;

	private readonly WPos origin;

	private readonly WDist radius;

	public EnemyCircleQuery(ActorMap map, Actor attacker, WPos origin, WDist radius)
	{
		this.map = map;
		this.attacker = attacker;
		this.origin = origin;
		this.radius = radius;
	}

	public IEnumerator<Actor> GetEnumerator()
	{
		return new EnemyCircleCursor(map, attacker, origin, radius);
	}

	IEnumerator IEnumerable.GetEnumerator()
	{
		return GetEnumerator();
	}
}
