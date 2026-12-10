// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;

using MarkView.Avalonia.Rendering;

namespace MarkView.Avalonia;

public partial class MarkdownViewer
{
    private SelectionAutoScroll? _selectionAutoScroll;
    // The horizontally scrollable code block under the pointer during a selection drag, and its sideways scrolling.
    private ScrollViewer? _selectionCodeScrollViewer;
    private SelectionAutoScroll? _selectionCodeAutoScroll;
    private bool _pressOnScrollBar;
    // That code block's horizontal offset the selection was last extended at.
    private double _selectionCodeOffset;
    // The scroll offset the selection was last extended at, during a drag.
    private double _dragOffset;

    /// <summary>The scrolling of the drag in progress held near or past an edge, while it runs, or <c>null</c>, for tests.</summary>
    internal SelectionAutoScroll? ActiveSelectionAutoScroll =>
        _selectionAutoScroll is { IsRunning: true } autoScroll ? autoScroll : null;

    /// <summary>The sideways scrolling of a code block during a selection drag, while it runs, or <c>null</c>, for tests.</summary>
    internal SelectionAutoScroll? ActiveSelectionCodeAutoScroll =>
        _selectionCodeAutoScroll is { IsRunning: true } autoScroll ? autoScroll : null;

    /// <summary>The code block's scroll viewer a selection drag scrolls sideways, or <c>null</c>, for tests.</summary>
    internal ScrollViewer? ActiveSelectionCodeScrollViewer => _selectionCodeScrollViewer;

    /// <summary>
    /// Asks for the frames a drag held near or past an edge scrolls on, instead of the top level's
    /// <see cref="TopLevel.RequestAnimationFrame"/>. Tests replace it, to run the frames themselves.
    /// </summary>
    internal Action<Action<TimeSpan>>? RequestAnimationFrame { get; set; }

    /// <summary>
    /// Extends the selection of the drag in progress to the pointer, and scrolls while the pointer is near or past the
    /// top or bottom edge (see <see cref="SelectionAutoScroll"/>).
    /// </summary>
    private void DragTo(PointerEventArgs e)
    {
        if (_scrollViewer is not { } scrollViewer)
        {
            _selectionLayer?.OnPointerMoved(e.GetPosition(_selectionLayer));
            return;
        }
        _selectionAutoScroll ??= new SelectionAutoScroll(scrollViewer);
        var topLevel = TopLevel.GetTopLevel(this);
        var requestFrame = RequestAnimationFrame ?? (topLevel is null ? null : topLevel.RequestAnimationFrame);
        // Stryker disable once Conditional : a viewer out of a window gets no pointer events
        var pointer = e.GetPosition(scrollViewer);
        _selectionAutoScroll.Update(pointer, requestFrame);
        UpdateCodeBlockAutoScroll(scrollViewer, e, pointer, requestFrame);
        ExtendDragSelection();
    }

    private void UpdateCodeBlockAutoScroll(
        ScrollViewer scrollViewer,
        PointerEventArgs e,
        Point pointer,
        Action<Action<TimeSpan>>? requestFrame)
    {
        var codeScrollViewer = _selectionCodeScrollViewer is { } active
            && IsPointerWithinVerticalBounds(active, scrollViewer, pointer.Y)
                ? active
                : FindCodeScrollViewerAtPointerY(scrollViewer, pointer);
        if (codeScrollViewer is null)
        {
            StopCodeBlockAutoScroll();
            return;
        }

        if (!ReferenceEquals(_selectionCodeScrollViewer, codeScrollViewer))
        {
            StopCodeBlockAutoScroll();
            _selectionCodeScrollViewer = codeScrollViewer;
            _selectionCodeAutoScroll = new SelectionAutoScroll(codeScrollViewer, horizontal: true);
            codeScrollViewer.LayoutUpdated += OnLayoutUpdatedFollowDrag;
            codeScrollViewer.ScrollChanged += OnCodeBlockScrollChanged;
        }

        _selectionCodeAutoScroll!.Update(e.GetPosition(codeScrollViewer), requestFrame);
    }

    private static bool IsPointerWithinVerticalBounds(ScrollViewer candidate, ScrollViewer document, double y) =>
        candidate.TranslatePoint(default, document) is { } origin
        && y >= origin.Y
        && y <= origin.Y + candidate.Bounds.Height;

    private ScrollViewer? FindCodeScrollViewerAtPointerY(ScrollViewer document, Point pointer)
    {
        if (DocumentRoot is not { } root)
            return null;

        var x = Math.Clamp(pointer.X, 0, Math.Max(0, document.Viewport.Width - 1));
        if (document.TranslatePoint(new Point(x, pointer.Y), root) is not { } point
            || root.GetVisualAt(point) is not { } hit)
        {
            return null;
        }

        for (Visual? visual = hit; visual is not null; visual = visual.GetVisualParent())
        {
            if (visual is Border { Classes: var classes } border && classes.Contains("markdown-code-block"))
            {
                return border.GetVisualDescendants().OfType<ScrollViewer>()
                    .FirstOrDefault(candidate =>
                        candidate.Classes.Contains("markdown-code-scroll")
                        && candidate.HorizontalScrollBarVisibility != ScrollBarVisibility.Disabled);
            }
        }

        return null;
    }

    private void StopCodeBlockAutoScroll()
    {
        if (_selectionCodeScrollViewer is { } codeScrollViewer)
        {
            codeScrollViewer.LayoutUpdated -= OnLayoutUpdatedFollowDrag;
            codeScrollViewer.ScrollChanged -= OnCodeBlockScrollChanged;
        }

        _selectionCodeAutoScroll?.Stop();
        _selectionCodeAutoScroll = null;
        _selectionCodeScrollViewer = null;
    }

    /// <summary>
    /// Extends the selection to the pointer's last position. Above or below the viewport, that is the text at its
    /// edge, which scrolling brings into view, rather than text out of view.
    /// </summary>
    private void ExtendDragSelection()
    {
        if (_selectionLayer is null || _scrollViewer is not { } scrollViewer || _selectionAutoScroll is not { } autoScroll)
            return;
        _dragOffset = scrollViewer.Offset.Y;
        if (_selectionCodeScrollViewer is { } codeScrollViewer
            && _selectionCodeAutoScroll is { } codeBlockAutoScroll)
        {
            _selectionCodeOffset = codeScrollViewer.Offset.X;
            var x = Math.Clamp(codeBlockAutoScroll.Pointer.X, 0, Math.Max(0, codeScrollViewer.Viewport.Width - 1));
            var y = Math.Clamp(codeBlockAutoScroll.Pointer.Y, 0, Math.Max(0, codeScrollViewer.Bounds.Height - 1));
            if (codeScrollViewer.TranslatePoint(new Point(x, y), _selectionLayer) is { } codePosition)
                _selectionLayer.OnPointerMoved(codePosition);
            return;
        }

        var pointer = autoScroll.Pointer;
        var clampedY = Math.Clamp(pointer.Y, 0, Math.Max(0, scrollViewer.Bounds.Height - 1));
        if (scrollViewer.TranslatePoint(pointer.WithY(clampedY), _selectionLayer) is { } position)
            _selectionLayer.OnPointerMoved(position);
    }

    // The document scrolled under a pointer held still in the middle of a drag (auto-scrolling, the mouse wheel, or
    // scroll anchoring): the text now under the pointer is where the selection ends. After layout, so that the text is
    // where the new offset shows it.
    private void OnLayoutUpdatedFollowDrag(object? sender, EventArgs e)
    {
        if (!_isDragging || _scrollViewer is not { } scrollViewer)
            return;

        var documentScrolled = scrollViewer.Offset.Y != _dragOffset;
        var codeScrolled = _selectionCodeScrollViewer is { } codeScrollViewer
            && codeScrollViewer.Offset.X != _selectionCodeOffset;
        if (documentScrolled || codeScrolled)
            ExtendDragSelection();
    }

    private void OnCodeBlockScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (!_isDragging || _selectionCodeScrollViewer is not { } codeScrollViewer
            || codeScrollViewer.Offset.X == _selectionCodeOffset)
        {
            return;
        }

        _selectionLayer?.InvalidateEntryBounds();
        ExtendDragSelection();
    }

    private void OnContentPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _tabStart = null;
        _pressOnScrollBar = IsScrollBarSource(e.Source);
        if (_pressOnScrollBar)
        {
            _isDragging = false;
            return;
        }

        if (!e.Properties.IsLeftButtonPressed || _selectionLayer is null) return;
        // Stryker disable once Statement : Avalonia's focus manager focuses the viewer on a mouse press as well
        Focus();
        _isDragging = false;
        _pressClickCount = e.ClickCount;
        _dragStart = e.GetPosition(_selectionLayer);
        _selectionLayer.OnPointerPressed(_dragStart, e.ClickCount);
    }

    /// <summary>
    /// A left mouse press no control took and that hit no text (beside a line, between blocks, in the padding): the next
    /// selection starts at the nearest text, as in a browser. A press outside the document (the padding) also
    /// captures the pointer for the document, so that a drag from there reaches its handlers.
    /// </summary>
    private void OnPointerPressedBesideText(PointerPressedEventArgs e)
    {
        // The open lightbox covers the document: its presses are its own.
        if (IsScrollBarSource(e.Source) || e.Pointer.Type != PointerType.Mouse || !e.Properties.IsLeftButtonPressed || _lightbox is not null
            || _selectionLayer is not { } layer
            || layer.GetVisualParent() is not InputElement content)
            return;
        var inContent = e.Source is Visual source
            && (ReferenceEquals(source, content) || content.IsVisualAncestorOf(source));
        if (inContent && layer.HasAnchor) return;

        var position = e.GetPosition(layer);
        if (!layer.OnPointerPressedBesideText(position, e.ClickCount)) return;
        _tabStart = null;
        // Stryker disable once Statement : Avalonia's focus manager focuses the viewer on a mouse press as well
        Focus();
        _isDragging = false;
        _pressClickCount = e.ClickCount;
        _dragStart = position;
        if (!inContent)
            e.Pointer.Capture(content);
    }

    private void OnContentPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_pressOnScrollBar) return;

        // Stryker disable once Statement : the document's grid comes with its layer, and what follows checks it too
        if (_selectionLayer is null) return;
        var pos = e.GetPosition(_selectionLayer);

        if (e.Properties.IsLeftButtonPressed)
        {
            if (!_isDragging)
            {
                var delta = pos - _dragStart;
                var dist = Math.Sqrt(delta.X * delta.X + delta.Y * delta.Y);
                if (dist > DragThreshold)
                {
                    _isDragging = true;
                    e.Pointer.Capture((IInputElement)sender!);
                }
            }
            if (_isDragging)
            {
                DragTo(e);
                e.Handled = true;
                return;
            }
        }

        // Update cursor on hover (no drag)
        UpdateHyperlinkCursor(pos);
    }

    private void OnContentPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_pressOnScrollBar)
        {
            _pressOnScrollBar = false;
            return;
        }

        if (_isDragging)
        {
            // Stryker disable Statement : releasing the capture ends the drag (OnContentPointerCaptureLost), and Avalonia
            // releases it on a release anyway
            EndDrag();
            e.Pointer.Capture(null);
            // Stryker restore Statement
            return;
        }

        // Left click without drag — check for hyperlink. A right click opens the context menu instead, and the
        // second click of a double-click selects a word of the link the first one opened.
        if (e.InitialPressMouseButton == MouseButton.Left && _pressClickCount <= 1 && _selectionLayer is not null)
            TryFireHyperlinkClick(e.GetPosition(_selectionLayer));
    }

    // The window lost the pointer in the middle of a drag (e.g. another window took it): the drag is over.
    private void OnContentPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        _pressOnScrollBar = false;
        if (_isDragging) EndDrag();
    }

    private static bool IsScrollBarSource(object? source)
    {
        for (Visual? visual = source as Visual; visual is not null; visual = visual.GetVisualParent())
        {
            if (visual is ScrollBar) return true;
        }

        return false;
    }

    private void EndDrag()
    {
        // Stryker disable once Boolean : every press clears it before it is read again
        _isDragging = false;
        _selectionAutoScroll?.Stop();
        _selectionAutoScroll = null;
        StopCodeBlockAutoScroll();
        _selectionLayer?.EndSelecting();
    }
}
