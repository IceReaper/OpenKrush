// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;

namespace OpenRA.Mods.Common.ShroudPerformance;

public sealed class MapGeometry
{
	public readonly Dictionary<long, GeometryTemplate> Ranges = new Dictionary<long, GeometryTemplate>();
}
