// SPDX-License-Identifier: GPL-3.0-or-later

using OpenRA.Graphics;
using OpenRA.Primitives;

namespace OpenRA.Traits;

public interface IRectangleMouseBounds
{
	bool TryMouseoverRectangle(Actor self, WorldRenderer renderer, out Rectangle rectangle);
}
