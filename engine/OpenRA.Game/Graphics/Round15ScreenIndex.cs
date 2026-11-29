// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections;
using System.Collections.Generic;
using OpenRA.Primitives;

namespace OpenRA.Graphics;

internal sealed class Round15ScreenIndex
{
    sealed class Entry
    {
        public Rectangle Bounds;
        public BinRange Bins;

        public Entry(Rectangle bounds, BinRange bins)
        {
            Bounds = bounds;
            Bins = bins;
        }
    }

    readonly struct BinRange
    {
        public readonly int Top;
        public readonly int Bottom;
        public readonly int Left;
        public readonly int Right;

        public BinRange(int top, int bottom, int left, int right)
        {
            Top = top;
            Bottom = bottom;
            Left = left;
            Right = right;
        }

        public bool Contains(int row, int col)
            => row >= Top && row < Bottom && col >= Left && col < Right;

        public bool SameAs(BinRange other)
            => Top == other.Top && Bottom == other.Bottom && Left == other.Left && Right == other.Right;
    }

    readonly Dictionary<Actor, Entry>[] bins;
    readonly Dictionary<Actor, Entry> entries = new Dictionary<Actor, Entry>();
    readonly int rows;
    readonly int cols;
    readonly int binSize;

    public Round15ScreenIndex(int width, int height, int binSize)
    {
        this.binSize = binSize;
        rows = Exts.IntegerDivisionRoundingAwayFromZero(height, binSize);
        cols = Exts.IntegerDivisionRoundingAwayFromZero(width, binSize);
        bins = new Dictionary<Actor, Entry>[rows * cols];
        for (var i = 0; i < bins.Length; i++)
            bins[i] = new Dictionary<Actor, Entry>();
    }

    public IEnumerable<Rectangle> ItemBounds
    {
        get
        {
            foreach (var entry in entries.Values)
                yield return entry.Bounds;
        }
    }

    public bool Contains(Actor actor) => entries.ContainsKey(actor);

    public void Add(Actor actor, Rectangle bounds)
    {
        ValidateBounds(actor, bounds);
        var range = RangeOf(bounds);
        var entry = new Entry(bounds, range);
        entries.Add(actor, entry);
        AddToBins(actor, entry, range, default);
    }

    public void Update(Actor actor, Rectangle bounds)
    {
        ValidateBounds(actor, bounds);
        var entry = entries[actor];
        if (bounds == entry.Bounds)
            return;

        var previous = entry.Bins;
        var next = RangeOf(bounds);
        if (!previous.SameAs(next))
        {
            RemoveFromBins(actor, previous, next);
            AddToBins(actor, entry, next, previous);
            entry.Bins = next;
        }

        entry.Bounds = bounds;
    }

    public bool Remove(Actor actor)
    {
        if (!entries.Remove(actor, out var entry))
            return false;

        RemoveFromBins(actor, entry.Bins, default);
        return true;
    }

    public IEnumerable<Actor> At(int2 location)
    {
        var col = (location.X / binSize).Clamp(0, cols - 1);
        var row = (location.Y / binSize).Clamp(0, rows - 1);
        foreach (var pair in bins[row * cols + col])
            if (pair.Value.Bounds.Contains(location))
                yield return pair.Key;
    }

    public IEnumerable<Actor> InBox(Rectangle box)
    {
        var range = RangeOf(box);
        if (range.Top >= range.Bottom || range.Left >= range.Right)
            yield break;

        var seen = new HashSet<Actor>();
        for (var row = range.Top; row < range.Bottom; row++)
            for (var col = range.Left; col < range.Right; col++)
            {
                var binBounds = new Rectangle(col * binSize, row * binSize, binSize, binSize);
                foreach (var pair in bins[row * cols + col])
                {
                    var bounds = pair.Value.Bounds;
                    if (bounds.IntersectsWith(box) && (binBounds.Contains(bounds) || seen.Add(pair.Key)))
                        yield return pair.Key;
                }
            }
    }

    internal void Round12AppendIntersecting(Rectangle box, HashSet<Actor> destination, Func<Actor, bool> valid)
    {
        var range = RangeOf(box);
        for (var row = range.Top; row < range.Bottom; row++)
            for (var col = range.Left; col < range.Right; col++)
                foreach (var pair in bins[row * cols + col])
                    if (pair.Value.Bounds.IntersectsWith(box) && valid(pair.Key))
                        destination.Add(pair.Key);
    }

    static void ValidateBounds(Actor actor, Rectangle bounds)
    {
        if (bounds.Width == 0 || bounds.Height == 0)
            throw new ArgumentException($"Bounds of actor {actor} are empty.", nameof(bounds));
    }

    BinRange RangeOf(Rectangle bounds)
    {
        // Rectangle also supports inverted sizes. Keep the native bin normalization and clipping.
        var top = Math.Max(0, Math.Min(bounds.Top, bounds.Bottom) / binSize);
        var left = Math.Max(0, Math.Min(bounds.Left, bounds.Right) / binSize);
        var bottom = Math.Min(rows, Exts.IntegerDivisionRoundingAwayFromZero(Math.Max(bounds.Top, bounds.Bottom), binSize));
        var right = Math.Min(cols, Exts.IntegerDivisionRoundingAwayFromZero(Math.Max(bounds.Left, bounds.Right), binSize));
        return new BinRange(top, bottom, left, right);
    }

    void AddToBins(Actor actor, Entry entry, BinRange range, BinRange retained)
    {
        for (var row = range.Top; row < range.Bottom; row++)
            for (var col = range.Left; col < range.Right; col++)
                if (!retained.Contains(row, col))
                    bins[row * cols + col].Add(actor, entry);
    }

    void RemoveFromBins(Actor actor, BinRange range, BinRange retained)
    {
        for (var row = range.Top; row < range.Bottom; row++)
            for (var col = range.Left; col < range.Right; col++)
                if (!retained.Contains(row, col))
                    bins[row * cols + col].Remove(actor);
    }
}
