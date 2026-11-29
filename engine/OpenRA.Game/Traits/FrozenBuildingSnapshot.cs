// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.ObjectModel;
using OpenRA.Primitives;

namespace OpenRA.Traits;

public sealed class FrozenBuildingSnapshot
{
	internal readonly Player Owner;

	internal readonly BitSet<TargetableType> TargetTypes;

	internal readonly ReadOnlyCollection<WPos> Positions;

	internal readonly int HP;

	internal readonly DamageState DamageState;

	internal readonly bool HasTooltip;

	internal readonly ITooltipInfo TooltipInfo;

	internal readonly Player TooltipOwner;

	internal FrozenBuildingSnapshot(FrozenActor source, ReadOnlyCollection<WPos> positions, bool hasTooltip)
	{
		Owner = source.Owner;
		TargetTypes = source.TargetTypes;
		Positions = positions;
		HP = source.HP;
		DamageState = source.DamageState;
		HasTooltip = hasTooltip;
		if (hasTooltip)
		{
			TooltipInfo = source.TooltipInfo;
			TooltipOwner = source.TooltipOwner;
		}
	}

	internal bool Matches(FrozenActor source, ReadOnlyCollection<WPos> positions, bool hasTooltip)
	{
		if (Owner != source.Owner || TargetTypes != source.TargetTypes || HP != source.HP || DamageState != source.DamageState || HasTooltip != hasTooltip || (hasTooltip && (TooltipInfo != source.TooltipInfo || TooltipOwner != source.TooltipOwner)))
		{
			return false;
		}
		if (Positions == positions)
		{
			return true;
		}
		if (Positions.Count != positions.Count)
		{
			return false;
		}
		for (int i = 0; i < Positions.Count; i++)
		{
			if (Positions[i] != positions[i])
			{
				return false;
			}
		}
		return true;
	}
}
