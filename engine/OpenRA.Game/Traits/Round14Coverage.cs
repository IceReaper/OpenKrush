// SPDX-License-Identifier: GPL-3.0-or-later

namespace OpenRA.Traits;

public readonly struct Round14Coverage
{
    readonly PPos[] offsets;
    readonly PPos center;

    public Round14Coverage(PPos[] offsets, PPos center)
    {
        this.offsets = offsets;
        this.center = center;
    }

    public int Count => offsets?.Length ?? 0;
    public bool HasOffsets => offsets != null;
    public PPos CellAt(int index) => new(center.U + offsets[index].U, center.V + offsets[index].V);
    public bool SameAs(Round14Coverage other) => ReferenceEquals(offsets, other.offsets) && center == other.center;
}
