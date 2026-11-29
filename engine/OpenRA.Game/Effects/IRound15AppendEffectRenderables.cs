// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using OpenRA.Graphics;

namespace OpenRA.Effects;

public interface IRound15AppendEffectRenderables
{
	bool TryAppendRenderables(WorldRenderer renderer, List<IRenderable> destination);
}
