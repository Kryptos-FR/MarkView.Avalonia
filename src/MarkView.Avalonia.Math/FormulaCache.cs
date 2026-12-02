// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia;
using Avalonia.Media;

namespace MarkView.Avalonia.Math;

/// <summary>
/// The pictures of the formulas rendered recently, by source, colour and font size, so that a formula
/// rendered again (a document re-rendered, a streamed paragraph updated, a theme switched back) is not
/// typeset again.
/// </summary>
/// <remarks>
/// Counts each picture as a bitmap of its size, 4 bytes per pixel at 96 DPI, as the core image cache counts
/// vector images, holds at most the capacity it was created with, and evicts the least recently used picture
/// first. An evicted picture stays valid while something shows it. Thread-safe.
/// </remarks>
internal sealed class FormulaCache(long capacity)
{
    /// <summary>The cache every formula uses.</summary>
    public static FormulaCache Shared { get; } = new(DefaultCapacity);

    /// <summary>The capacity of <see cref="Shared"/>, in bytes of pixels as counted here: about two thousand inline formulas.</summary>
    public const long DefaultCapacity = 16 * 1024 * 1024;

    private readonly Lock _gate = new();
    // Most recently used first.
    private readonly LinkedList<(Key Key, IImage Image, long Cost)> _recency = new();
    private readonly Dictionary<Key, LinkedListNode<(Key Key, IImage Image, long Cost)>> _entries = [];
    private long _bytes;

    /// <summary>The number of cached pictures.</summary>
    public int Count
    {
        get { lock (_gate) return _entries.Count; }
    }

    /// <summary>The bytes of pixels of the cached pictures, as counted here.</summary>
    public long Bytes
    {
        get { lock (_gate) return _bytes; }
    }

    /// <summary>Removes every cached picture.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _entries.Clear();
            _recency.Clear();
            _bytes = 0;
        }
    }

    /// <summary>
    /// Returns the picture cached for the formula, or renders it with <paramref name="render"/> and caches
    /// it. An exception from <paramref name="render"/> propagates and nothing is cached.
    /// </summary>
    public IImage GetOrAdd(string latex, Color color, float fontSize, Func<IImage> render)
    {
        var key = new Key(latex, color, fontSize);
        lock (_gate)
        {
            if (_entries.TryGetValue(key, out var node))
            {
                _recency.Remove(node);
                _recency.AddFirst(node);
                return node.Value.Image;
            }
        }

        // Rendered outside the lock: two threads rendering the same formula at once both render it.
        var image = render();
        var cost = CostOf(image.Size);
        if (cost > capacity)
            return image;
        lock (_gate)
        {
            if (_entries.TryGetValue(key, out var node))
                return node.Value.Image;
            _entries[key] = _recency.AddFirst((key, image, cost));
            _bytes += cost;
            while (_bytes > capacity)
            {
                var last = _recency.Last!.Value;
                _entries.Remove(last.Key);
                _recency.RemoveLast();
                _bytes -= last.Cost;
            }
        }
        return image;
    }

    private static long CostOf(Size size) =>
        4L * (long)System.Math.Ceiling(size.Width) * (long)System.Math.Ceiling(size.Height);

    private readonly record struct Key(string Latex, Color Color, float FontSize);
}
