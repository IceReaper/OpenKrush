// SPDX-License-Identifier: GPL-3.0-or-later

using OpenRA.Mods.Common.Pathfinder;

namespace OpenRA.Mods.Common.Round4Performance;

public sealed class LayerCleaningJob
{
	public LayerCleaningState State;

	public CellLayer<CellInfo> Layer;
}
