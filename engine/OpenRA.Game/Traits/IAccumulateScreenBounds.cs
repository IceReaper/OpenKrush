// SPDX-License-Identifier: GPL-3.0-or-later

using OpenRA.Graphics;
using OpenRA.Primitives;

namespace OpenRA.Traits;

public interface IAccumulateScreenBounds
{
	bool TryAccumulateScreenBounds(Actor self, WorldRenderer renderer, ref Rectangle bounds);
}
