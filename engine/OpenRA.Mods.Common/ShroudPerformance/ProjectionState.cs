// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using OpenRA.Traits;

namespace OpenRA.Mods.Common.ShroudPerformance;

public sealed class ProjectionState
{
	public Map Map;

	public List<WPos> Previous = new List<WPos>();

	public List<WPos> Current = new List<WPos>();

	public HashSet<PPos> Union = new HashSet<PPos>();

	public WDist Min;

	public WDist Max;

	public int HeightDelta;

	public PPos[] Cells;

	public PPos[] Applied;

	public Player Owner;

	public Player[] Players;

	public PlayerRelationship[] Relationships;
}
