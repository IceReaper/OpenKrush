// SPDX-License-Identifier: GPL-3.0-or-later

namespace OpenRA.Traits;

public interface IRound19FrozenRenderObserver
{
	void Round19NeedRenderablesChanged(bool pending);
}
