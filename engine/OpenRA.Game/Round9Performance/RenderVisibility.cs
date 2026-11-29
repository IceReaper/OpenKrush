// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using OpenRA.Graphics;

namespace OpenRA.Round9Performance;

internal static class RenderVisibility
{
	internal static readonly IEnumerable<IRenderable> PassThrough = new List<IRenderable>();
}
