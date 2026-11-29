// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections;
using System.Collections.Generic;
using OpenRA.Mods.Common.Traits;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.Common.Round5Performance;

public sealed class EnemyCircleCursor : IEnumerator<Actor>, IDisposable, IEnumerator
{
	private readonly ActorMap map;

	private readonly Actor attacker;

	private readonly WPos origin;

	private readonly long squared;

	private readonly int left;

	private readonly int top;

	private readonly int right;

	private readonly int bottom;

	private readonly int minCol;

	private readonly int maxCol;

	private readonly int maxRow;

	private int row;

	private int col;

	private bool active;

	private bool ended;

	private List<Actor>.Enumerator actors;

	private Actor current;

	public Actor Current => current;

	object IEnumerator.Current => current;

	public EnemyCircleCursor(ActorMap map, Actor attacker, WPos origin, WDist radius)
	{
		this.map = map;
		this.attacker = attacker;
		this.origin = origin;
		squared = radius.LengthSquared;
		left = Math.Min(origin.X - radius.Length, origin.X + radius.Length);
		right = Math.Max(origin.X - radius.Length, origin.X + radius.Length);
		top = Math.Min(origin.Y - radius.Length, origin.Y + radius.Length);
		bottom = Math.Max(origin.Y - radius.Length, origin.Y + radius.Length);
		Rectangle rectangle = map.CircleQueryBins(origin, radius);
		row = rectangle.Top;
		minCol = rectangle.Left;
		col = minCol;
		maxCol = rectangle.Right;
		maxRow = rectangle.Bottom;
	}

	public bool MoveNext()
	{
		if (ended)
		{
			return false;
		}
		while (row <= maxRow)
		{
			if (!active)
			{
				actors = map.CircleQueryBin(row, col).GetEnumerator();
				active = true;
			}
			while (actors.MoveNext())
			{
				Actor actor = actors.Current;
				if (!actor.IsInWorld)
				{
					continue;
				}
				if (actor.Owner != null && attacker.Owner.RelationshipWith(actor.Owner) == PlayerRelationship.Ally && actor.OccupiesSpace != null)
				{
					Type type = actor.OccupiesSpace.GetType();
					if (type == typeof(Mobile) || type == typeof(Building) || type == typeof(Aircraft))
					{
						continue;
					}
				}
				WPos a = actor.CenterPosition;
				if (left <= a.X && a.X <= right && top <= a.Y && a.Y <= bottom && (a - origin).HorizontalLengthSquared <= squared)
				{
					current = actor;
					return true;
				}
			}
			actors.Dispose();
			active = false;
			if (++col > maxCol)
			{
				col = minCol;
				row++;
			}
		}
		current = null;
		ended = true;
		return false;
	}

	public void Reset()
	{
		throw new NotSupportedException();
	}

	public void Dispose()
	{
		if (active)
		{
			actors.Dispose();
		}
		active = false;
		ended = true;
		current = null;
	}
}
