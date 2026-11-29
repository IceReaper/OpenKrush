// SPDX-License-Identifier: GPL-3.0-or-later

namespace OpenRA.ParallelPerformance;

public struct SyncGroup
{
	internal Actor.SyncHash[] Hashes;

	public int Index;

	public int Factor;

	public uint round14ActorId;

	public int round14Audit;
}
