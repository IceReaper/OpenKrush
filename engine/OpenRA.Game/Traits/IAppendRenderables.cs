// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using OpenRA.Graphics;

namespace OpenRA.Traits;

public interface IAppendRenderables
{
	bool TryAppendRenderables(Actor self, WorldRenderer renderer, List<IRenderable> destination);
}
