// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;

namespace OpenRA.Traits;

internal struct TargetPositionCursor : IDisposable
{
	private readonly Actor actor;

	private readonly ITargetablePositions[] traits;

	private int traitIndex;

	private bool singlePending;

	private IReadOnlyList<WPos> list;

	private int listIndex;

	private IEnumerator<WPos> enumerator;

	internal WPos Current { get; private set; }

	internal TargetPositionCursor(Actor actor, ITargetablePositions[] traits)
	{
		this = default;
		this.actor = actor;
		this.traits = traits;
		while (traitIndex < traits.Length && !traits[traitIndex].IsTraitEnabled())
		{
			traitIndex++;
		}
		if (traitIndex == traits.Length)
		{
			Current = actor.CenterPosition;
			singlePending = true;
		}
	}

	internal TargetPositionCursor(IEnumerable<WPos> positions)
	{
		this = default;
		SetPositions(positions);
	}

	private void SetPositions(IEnumerable<WPos> positions)
	{
		list = positions as IReadOnlyList<WPos>;
		listIndex = 0;
		enumerator = ((positions != null && list == null) ? positions.GetEnumerator() : null);
	}

	internal bool MoveNext()
	{
		if (singlePending)
		{
			singlePending = false;
			return true;
		}
		while (true)
		{
			if (list != null)
			{
				if (listIndex < list.Count)
				{
					Current = list[listIndex++];
					return true;
				}
				list = null;
			}
			else if (enumerator != null)
			{
				if (enumerator.MoveNext())
				{
					Current = enumerator.Current;
					return true;
				}
				Dispose();
			}
			if (traits == null || traitIndex == traits.Length)
			{
				break;
			}
			ITargetablePositions targetablePositions = traits[traitIndex++];
			if (targetablePositions.IsTraitEnabled())
			{
				SetPositions(targetablePositions.TargetablePositions(actor));
			}
		}
		return false;
	}

	public void Dispose()
	{
		IEnumerator<WPos> enumerator = this.enumerator;
		this.enumerator = null;
		enumerator?.Dispose();
	}
}
