// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using OpenRA.Traits;

namespace OpenRA.Mods.Common.Traits;

internal sealed class Round15FrozenGeometry
{
	private ITargetablePositions[] shapes;

	private int traitVersion;

	private bool initialized;

	private ulong enabledShapes;

	private WPos center;

	private WRot round18Orientation;

	private bool round18UsesOrientation;

	public bool IsUnchanged(Actor actor)
	{
		if (actor == null || actor.Disposed)
		{
			initialized = false;
			return false;
		}
		bool flag = initialized && traitVersion == actor.TraitQueryVersion;
		if (!flag)
		{
			List<ITargetablePositions> list = new List<ITargetablePositions>();
			round18UsesOrientation = false;
			foreach (ITargetablePositions item in actor.TraitsImplementing<ITargetablePositions>())
			{
				if (list.Count == 64 || item.GetType() != typeof(HitShape))
				{
					list = null;
					break;
				}
				HitShapeInfo info = ((HitShape)item).Info;
				if (!((HitShape)item).Round15StaticPositions(info))
				{
					list = null;
					break;
				}
				list.Add(item);
				round18UsesOrientation |= info.TargetableOffsets.Length != 0;
			}
			shapes = list?.ToArray();
			traitVersion = actor.TraitQueryVersion;
			initialized = true;
		}
		if (shapes == null)
		{
			return false;
		}
		ulong num = 0uL;
		for (int i = 0; i < shapes.Length; i++)
		{
			if (shapes[i].IsTraitEnabled())
			{
				num |= (ulong)(1L << i);
			}
		}
		WPos other = actor.CenterPosition;
		WRot other2 = (round18UsesOrientation ? actor.Orientation : default(WRot));
		bool result = flag && enabledShapes == num && center == other && round18Orientation == other2;
		enabledShapes = num;
		center = other;
		round18Orientation = other2;
		return result;
	}

	public void Invalidate()
	{
		initialized = false;
	}
}
