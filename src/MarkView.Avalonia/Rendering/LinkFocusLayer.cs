// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.VisualTree;

using MarkView.Avalonia.Rendering.Inlines;

namespace MarkView.Avalonia.Rendering;

/// <summary>
/// A transparent overlay, placed over the markdown <see cref="StackPanel"/> like
/// <see cref="DocumentSelectionLayer"/>, that hosts one <see cref="LinkFocusTarget"/> per link and
/// keeps each one over its link's text. It also records the document's keyboard stops in reading
/// order: those targets, and the focusable controls renderers emitted (e.g. a video embed's button).
/// </summary>
internal sealed class LinkFocusLayer : Panel
{
    private readonly List<IInputElement> _stops = [];

    private readonly Action<MarkdownHyperlink> _activate;

    /// <summary>Creates an empty layer whose link targets call <paramref name="activate"/>.</summary>
    internal LinkFocusLayer(Action<MarkdownHyperlink> activate)
    {
        _activate = activate;
        IsHitTestVisible = false;
    }

    /// <summary>Creates the layer for the document rendered into <paramref name="root"/>.</summary>
    public static LinkFocusLayer Create(Panel root, Action<MarkdownHyperlink> activate)
    {
        var layer = new LinkFocusLayer(activate);
        layer.Collect(root);
        return layer;
    }

    /// <summary>
    /// The panel whose children are the document's top-level controls. When it is a
    /// <see cref="VirtualizingBlockPanel"/>, the stops of the blocks it left out of the visual tree still count.
    /// </summary>
    public Panel? Document { get; set; }

    /// <summary>
    /// How far down the document shows, from the top of the layer: stops past it are hidden (see
    /// <see cref="MarkdownViewer.MaxLines"/>). Infinity when the whole document shows.
    /// </summary>
    internal double VisibleHeight { get; set; } = double.PositiveInfinity;

    /// <summary>The number of keyboard stops recorded, in reading order.</summary>
    internal int StopCount => _stops.Count;

    /// <summary>The number of <see cref="LinkFocusTarget"/> children hosted by the layer.</summary>
    internal int TargetCount => Children.Count;

    /// <summary>
    /// Drops every keyboard stop from index <paramref name="stopCount"/> on and every link target
    /// from index <paramref name="targetCount"/> on, so the layer holds only what an earlier
    /// <see cref="StopCount"/> and <see cref="TargetCount"/> described. The discarded targets are
    /// also removed from their text blocks.
    /// </summary>
    /// <remarks>
    /// <paramref name="stopCount"/> and <paramref name="targetCount"/> must be values of
    /// <see cref="StopCount"/> and <see cref="TargetCount"/> taken together at a root-child boundary:
    /// after <see cref="Collect"/> has run on a whole child of the root panel, never in the middle of
    /// one. A text block's targets are cleared from it as a whole, so a cut inside a text block would
    /// also drop the targets of the links it keeps.
    /// </remarks>
    internal void TruncateTo(int stopCount, int targetCount)
    {
        // Stryker disable Statement : List.RemoveRange rejects the same counts, before it changes anything
        ArgumentOutOfRangeException.ThrowIfNegative(stopCount);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(stopCount, _stops.Count);
        // Stryker restore Statement
        ArgumentOutOfRangeException.ThrowIfNegative(targetCount);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(targetCount, Children.Count);

        Splice(stopCount, _stops.Count - stopCount, targetCount, Children.Count - targetCount, null);
    }

    /// <summary>
    /// Replaces <paramref name="stopRemoveCount"/> keyboard stops from index <paramref name="stopStart"/>
    /// and <paramref name="targetRemoveCount"/> link targets from index <paramref name="targetStart"/>
    /// with the stops and targets <paramref name="collected"/> holds, which it gives up. The discarded
    /// targets are also removed from their text blocks. As for <see cref="TruncateTo"/>, the ranges
    /// must be those of whole children of the root panel.
    /// </summary>
    internal void Splice(int stopStart, int stopRemoveCount, int targetStart, int targetRemoveCount, LinkFocusLayer? collected)
    {
        _stops.RemoveRange(stopStart, stopRemoveCount);
        for (var i = targetStart; i < targetStart + targetRemoveCount; i++)
        {
            if (Children[i] is LinkFocusTarget target)
                target.TextBlock.LinkTargets = null;
        }
        Children.RemoveRange(targetStart, targetRemoveCount);

        if (collected is null)
            return;
        _stops.InsertRange(stopStart, collected._stops);
        collected._stops.Clear();
        var targets = collected.Children.ToList();
        collected.Children.Clear();
        Children.InsertRange(targetStart, targets);
    }

    /// <summary>
    /// The keyboard stops a user can reach now, in reading order. Stops inside hidden content
    /// (e.g. a collapsed block, or lines past <see cref="VisibleHeight"/>) are skipped, and so are
    /// controls that left the document (e.g. an image replaced by its failure placeholder): they
    /// can't take the focus, so Tab would stay put.
    /// </summary>
    public List<IInputElement> GetActiveStops()
    {
        var stops = new List<IInputElement>(_stops.Count);
        foreach (var stop in _stops)
        {
            var visible = stop is LinkFocusTarget target
                ? target.TextBlock.IsEffectivelyVisible && StartsAboveCut(target.TextBlock, () => target.GeometryBounds.Top)
                : stop.IsEffectivelyVisible && stop.IsEffectivelyEnabled
                    && (((Visual)stop).IsAttachedToVisualTree() || Document is VirtualizingBlockPanel panel && panel.BlockOf((Visual)stop) is not null)
                    && StartsAboveCut((Visual)stop, () => ((Visual)stop).TranslatePoint(default, this)?.Y);
            if (visible) stops.Add(stop);
        }
        return stops;
    }

    /// <summary>
    /// Whether a stop starts above <see cref="VisibleHeight"/>, where <paramref name="ownTop"/> gives its top in
    /// the layer (<c>null</c>: unknown, taken as shown). A stop in a block that the
    /// <see cref="VirtualizingBlockPanel"/> left out of the visual tree has no position of its own: its block's
    /// last known top stands for it.
    /// </summary>
    private bool StartsAboveCut(Visual stop, Func<double?> ownTop)
    {
        if (double.IsPositiveInfinity(VisibleHeight))
            return true;
        if (Document is VirtualizingBlockPanel panel && panel.BlockOf(stop) is { } block && !panel.IsAttached(block))
            return panel.TranslatePoint(new Point(0, panel.TopOf(block)), this) is not { } blockTop || blockTop.Y < VisibleHeight;
        return ownTop() is not { } top || top < VisibleHeight;
    }

    /// <summary>
    /// Records the keyboard stops under <paramref name="control"/> after those already collected, and
    /// hosts a target for each link.
    /// </summary>
    internal void Collect(Control control)
    {
        switch (control)
        {
            case MarkdownSelectableTextBlock { Inlines: { } inlines } textBlock:
                var offset = 0;
                CollectInlines(textBlock, inlines, ref offset);
                break;
            case InputElement input when input.Focusable && input.IsTabStop:
                _stops.Add(input);
                break;
            case Panel panel:
                foreach (var child in panel.Children)
                    Collect(child);
                break;
            case Decorator { Child: { } child }:
                Collect(child);
                break;
        }
    }

    // Offsets follow MarkdownSelectableTextBlock.MeasureInlineLength, which matches the text layout's.
    private void CollectInlines(MarkdownSelectableTextBlock textBlock, InlineCollection inlines, ref int offset)
    {
        foreach (var inline in inlines)
        {
            var length = MarkdownSelectableTextBlock.MeasureInlineLength(inline);
            switch (inline)
            {
                // A link without a usable address can't be opened, so it isn't a stop.
                case MarkdownHyperlink { NavigateUri: not null } link when length > 0:
                    var target = new LinkFocusTarget(textBlock, link, offset, length, _activate);
                    Children.Add(target);
                    _stops.Add(target);
                    (textBlock.LinkTargets ??= []).Add(target);
                    break;
                case MarkdownHyperlink:
                    break;
                case Span span:
                    var spanOffset = offset;
                    CollectInlines(textBlock, span.Inlines, ref spanOffset);
                    break;
                case InlineUIContainer { Child: { } child }:
                    var firstStop = _stops.Count;
                    Collect(child);
                    for (var i = firstStop; i < _stops.Count; i++)
                        KeepFocusAcrossArrange((InputElement)_stops[i]);
                    break;
            }
            offset += length;
        }
    }

    /// <summary>
    /// A text block removes and re-adds its embedded controls on every arrange (e.g. once a video
    /// thumbnail has loaded), and Avalonia drops the focus of a control that is removed, which would
    /// leave a keyboard user nowhere. Gives the focus back, the same way it was given, once the
    /// control is re-added, without the scroll viewer around it bringing it into view as it does a
    /// newly focused control: the arrange may come from a scroll (e.g. on Windows, from each wheel
    /// notch), which would otherwise be undone as soon as the control starts to leave the view.
    /// </summary>
    private static void KeepFocusAcrossArrange(InputElement control)
    {
        NavigationMethod? refocus = null;
        var suppressing = false;
        control.DetachedFromVisualTree += (_, _) =>
            refocus = !control.IsFocused ? null
                : control.Classes.Contains(":focus-visible") ? NavigationMethod.Tab : NavigationMethod.Pointer;
        control.AttachedToVisualTree += (_, _) =>
        {
            if (refocus is not { } method) return;
            refocus = null;
            if (!suppressing)
            {
                // The control is re-added in the middle of an arrange, so it is not laid out yet, and
                // Avalonia then defers the request to bring it into view to the end of the layout pass.
                suppressing = true;
                control.AddHandler(RequestBringIntoViewEvent, SuppressBringIntoView);
                control.LayoutUpdated += StopSuppressing;
            }
            control.Focus(method);
        };

        void StopSuppressing(object? sender, EventArgs e)
        {
            suppressing = false;
            control.LayoutUpdated -= StopSuppressing;
            control.RemoveHandler(RequestBringIntoViewEvent, SuppressBringIntoView);
        }
    }

    private static void SuppressBringIntoView(object? sender, RequestBringIntoViewEventArgs e) => e.Handled = true;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        LayoutUpdated += OnLayoutUpdated;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        LayoutUpdated -= OnLayoutUpdated;
    }

    // A text block can move without this layer being re-arranged (an image above it finished
    // loading, a block was collapsed), so check after every layout pass whether a target is stale.
    private void OnLayoutUpdated(object? sender, EventArgs e)
    {
        var stale = false;
        foreach (var child in Children)
            stale |= ((LinkFocusTarget)child).UpdateGeometry(this);
        if (stale)
            InvalidateArrange();
    }

    // Takes no room of its own: the document's size is the root panel's. Arrange measures each
    // target (to nothing) on its own.
    protected override Size MeasureOverride(Size availableSize) => default;

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var child in Children)
        {
            var target = (LinkFocusTarget)child;
            // Stryker disable once Statement : OnLayoutUpdated would catch up one layout pass later
            target.UpdateGeometry(this);
            target.Arrange(target.GeometryBounds);
        }
        return finalSize;
    }

    // Each target is reported inside its paragraph instead (see MarkdownSelectableTextBlock's peer).
    protected override AutomationPeer OnCreateAutomationPeer() => new ChildlessPeer(this);

    private sealed class ChildlessPeer(Control owner) : NoneAutomationPeer(owner)
    {
        protected override IReadOnlyList<AutomationPeer>? GetChildrenCore() => null;
    }
}
