// SPDX-License-Identifier: GPL-3.0-or-later

using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Common.Round7Performance;

internal struct MobileFootprint
{
	public readonly CPos First;

	public readonly CPos Second;

	public readonly bool HasSecond;

	private MobileFootprint(Mobile mobile)
	{
		First = mobile.FromCell;
		Second = mobile.ToCell;
		HasSecond = First != Second && !mobile.Info.LocomotorInfo.SharesCell;
		if (!HasSecond)
		{
			First = Second;
		}
	}

	public static bool TryRead(IOccupySpace space, out MobileFootprint cells)
	{
		if (space != null && space.GetType() == typeof(Mobile))
		{
			cells = new MobileFootprint((Mobile)space);
			return true;
		}
		cells = default;
		return false;
	}
}
