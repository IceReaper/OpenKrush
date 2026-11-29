// SPDX-License-Identifier: GPL-3.0-or-later

namespace OpenRA.Traits;

public interface IRound18TargetPositionSource
{
	bool Round18TryGetPositions(Actor actor, out WPos[] positions);
}
