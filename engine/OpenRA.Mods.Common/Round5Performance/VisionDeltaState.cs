// SPDX-License-Identifier: GPL-3.0-or-later

using OpenRA.Traits;

namespace OpenRA.Mods.Common.Round5Performance;

public sealed class VisionDeltaState
{
	public PPos[] Cells;

	public Player Owner;

	public Player[] Players;

	public PlayerRelationship[] Relationships;

	public WDist Min;

	public WDist Max;

	public int Height;

	public bool Eligible;
}
