// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using System.Buffers;
using System.Text;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace MarkView.Avalonia.Rendering;

/// <summary>
/// A transparent overlay control that owns document-wide text selection.
/// Placed as a sibling of the markdown <see cref="StackPanel"/> in a single-cell
/// <see cref="Grid"/>, it receives coordinate-translated pointer events from
/// <see cref="MarkdownViewer"/> and paints selection highlights via <see cref="Render"/>.
/// Selection is expressed as two absolute char offsets in the flat document char space.
/// The layer also finds text in its entries and paints the matches under the selection.
/// </summary>
internal sealed class DocumentSelectionLayer : Control
{
    private static readonly ImmutableSolidColorBrush SelectionBrush =
        new(Colors.CornflowerBlue, 0.35);

    // Used when the theme does not define MarkdownFindMatchBackground / MarkdownFindCurrentMatchBackground,
    // with the same values as MarkdownTheme.axaml.
    private static readonly ImmutableSolidColorBrush LightFindMatchBrush = new(Color.FromRgb(0xFF, 0xF1, 0x76));
    private static readonly ImmutableSolidColorBrush LightCurrentFindMatchBrush = new(Color.FromRgb(0xFF, 0xC5, 0x84));
    private static readonly ImmutableSolidColorBrush DarkFindMatchBrush = new(Color.FromRgb(0x45, 0x3A, 0x00));
    private static readonly ImmutableSolidColorBrush DarkCurrentFindMatchBrush = new(Color.FromRgb(0x65, 0x2A, 0x00));

    /// <summary>Defines the <see cref="FindMatchBrush"/> property.</summary>
    public static readonly StyledProperty<IBrush?> FindMatchBrushProperty =
        AvaloniaProperty.Register<DocumentSelectionLayer, IBrush?>(nameof(FindMatchBrush));

    /// <summary>Defines the <see cref="CurrentFindMatchBrush"/> property.</summary>
    public static readonly StyledProperty<IBrush?> CurrentFindMatchBrushProperty =
        AvaloniaProperty.Register<DocumentSelectionLayer, IBrush?>(nameof(CurrentFindMatchBrush));

    private readonly List<IndexEntry> _entries = [];
    private int _totalLength;

    // Anchor and focus as absolute char offsets.
    private int? _anchor;
    private int? _focus;

    // What the last press selects at a time (a double-click words, a triple-click paragraphs), and the unit it
    // selected, which a drag from that press keeps selected.
    private SelectionUnit _unit;
    private (int Start, int End) _pressedUnit;

    // The range last reported through SelectionChanged; null when it was empty.
    private (int Start, int End)? _reportedRange;

    // Whether SelectionChanged was raised since the drag in progress started.
    private bool _changedWhileSelecting;

    // The text GetSelectedText last built, the range it was built for and the indices of the entries in
    // that range that were hidden then, in order.
    private string? _selectedText;
    private (int Start, int End) _selectedTextRange;
    private int[] _selectedTextHidden = [];

    // Line endings other than '\n', which the selected text is normalised from.
    private static readonly SearchValues<char> OtherLineEndings = SearchValues.Create("\r\f\u0085\u2028\u2029");

    private readonly List<FindMatch> _findMatches = [];

    static DocumentSelectionLayer()
    {
        AffectsRender<DocumentSelectionLayer>(FindMatchBrushProperty, CurrentFindMatchBrushProperty);
    }

    public DocumentSelectionLayer()
    {
        IsHitTestVisible = false;
        EffectiveViewportChanged += OnEffectiveViewportChanged;
        Bind(FindMatchBrushProperty, this.GetResourceObservable("MarkdownFindMatchBackground"));
        Bind(CurrentFindMatchBrushProperty, this.GetResourceObservable("MarkdownFindCurrentMatchBackground"));
    }

    /// <summary>
    /// The background of every find match but the current one, from the <c>MarkdownFindMatchBackground</c>
    /// resource; <c>null</c> when no such resource is found, a built-in colour is then used.
    /// </summary>
    public IBrush? FindMatchBrush
    {
        get => GetValue(FindMatchBrushProperty);
        set => SetValue(FindMatchBrushProperty, value);
    }

    /// <summary>
    /// The background of the current find match, from the <c>MarkdownFindCurrentMatchBackground</c>
    /// resource; <c>null</c> when no such resource is found, a built-in colour is then used.
    /// </summary>
    public IBrush? CurrentFindMatchBrush
    {
        get => GetValue(CurrentFindMatchBrushProperty);
        set => SetValue(CurrentFindMatchBrushProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        // Stryker disable once Statement : the base method is empty
        base.OnAttachedToVisualTree(e);
        LayoutUpdated += OnLayoutUpdated;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        // Stryker disable once Statement : the base method is empty
        base.OnDetachedFromVisualTree(e);
        LayoutUpdated -= OnLayoutUpdated;
    }

    /// <summary>
    /// The panel whose children are the document's top-level controls, which the registered entries are part
    /// of. Once it is set, only the entries of the top-level controls in view are highlighted, and only those
    /// under the pointer are hit-tested; without it, every entry is.
    /// </summary>
    public Panel? Document { get; set; }

    /// <summary>The number of layout passes so far: bounds an entry cached in an earlier one are stale.</summary>
    internal int LayoutCount { get; private set; }

    // The part of the layer in view, in its own coordinates; null until the layer is told.
    private Rect? _viewport;

    // The children of Document shown in the last layout pass, in order, with their extent in the layer.
    private readonly List<(int Index, double Top, double Bottom)> _shownBlocks = [];
    private int _shownBlocksLayout = -1;

    private void OnEffectiveViewportChanged(object? sender, EffectiveViewportChangedEventArgs e)
    {
        _viewport = e.EffectiveViewport;
        // What was out of view and left out of the highlight may be in view now.
        // Stryker disable once all : drawing again without any match draws the same nothing, and a headless test cannot see a redraw
        if (_anchor is not null || _findMatches.Count > 0)
            InvalidateVisual();
    }

    private void OnLayoutUpdated(object? sender, EventArgs e)
    {
        InvalidateEntryBounds();
    }

    /// <summary>Invalidates cached text bounds after a descendant scroll changes without a layout pass on this layer.</summary>
    internal void InvalidateEntryBounds()
    {
        // Every cached bound becomes stale, to be computed again when next needed.
        LayoutCount++;

        // Text can move without the layer itself being laid out again, as when a code block with a
        // maximum height scrolls inside itself, so the highlight is drawn again where it now is.
        // Find matches move the same way, and with the text when it wraps differently.
        // Stryker disable once Equality,Logical : drawing again without any match draws the same nothing
        if (_anchor is not null || _findMatches.Count > 0)
            InvalidateVisual();
    }

    /// <summary>
    /// Raised when the selected range changes: each drag step that moves its end, <see cref="SelectAll"/>,
    /// <see cref="ClearSelection"/>, a press that clears it, a <see cref="TruncateTo"/> that shortens or
    /// clears it. Not raised when the range stays the same, except once more when a drag that changed it
    /// ends (<see cref="EndSelecting"/>), with <see cref="IsSelecting"/> then <c>false</c>.
    /// </summary>
    public event EventHandler? SelectionChanged;

    /// <summary>Whether a non-empty range is selected.</summary>
    public bool HasSelection => SelectedRange is not null;

    /// <summary>Whether a drag is moving the end of the selection, from its first step to <see cref="EndSelecting"/>.</summary>
    public bool IsSelecting { get; private set; }

    /// <summary>
    /// The selected range in reading order, <c>null</c> when it is empty. Ends at the first text past
    /// <see cref="VisibleHeight"/>, so that a preview cut by <see cref="MarkdownViewer.MaxLines"/> selects and
    /// copies only what it shows.
    /// </summary>
    public (int Start, int End)? SelectedRange
    {
        get
        {
            if (_anchor is not { } anchor || _focus is not { } focus || anchor == focus)
                return null;
            var (start, end) = (Math.Min(anchor, focus), Math.Max(anchor, focus));
            if (CutOffset() is { } cut)
                (start, end) = (Math.Min(start, cut), Math.Min(end, cut));
            return start == end ? null : (start, end);
        }
    }

    /// <summary>
    /// How far down the document shows, from the top of the layer (see <see cref="MarkdownViewer.MaxLines"/>):
    /// the text past it can't be selected or copied. Infinity when the whole document shows.
    /// </summary>
    internal double VisibleHeight
    {
        get;
        set
        {
            // Stryker disable once Statement : setting the height it has selects the same range and draws the same
            if (field.Equals(value)) return;
            field = value;
            // Stryker disable once Statement : a headless test cannot see a redraw
            InvalidateVisual();
            ReportSelectionChange();
        }
    } = double.PositiveInfinity;

    /// <summary>
    /// The offset where the text past <see cref="VisibleHeight"/> begins: the start of the first line that starts
    /// at or below it, or the end of the entry before it, or <c>null</c> when the whole document shows. An entry that has no position, as in a
    /// block the virtualizing panel left out of the visual tree, is past it: the blocks shown are laid out.
    /// </summary>
    private int? CutOffset()
    {
        if (double.IsPositiveInfinity(VisibleHeight))
            return null;
        // Layout rounding can leave a line a fraction of a pixel above the cut it ends at.
        var cut = VisibleHeight - 0.5;
        // The end of the last entry shown: a cut between two entries leaves out the separator after it.
        int? shownEnd = null;
        foreach (var entry in _entries)
        {
            if (IsHidden(entry))
                continue;
            if (!EnsureBounds(entry))
                return shownEnd ?? entry.AbsStart;
            var bounds = entry.CachedBounds!.Value;
            if (bounds.Top >= cut)
                return shownEnd ?? entry.AbsStart;
            shownEnd = entry.AbsEnd;
            // A local, not a pattern variable: Stryker drops every mutant of a method where one leaves it unassigned.
            var textBlock = entry.TextBlock;
            if (bounds.Bottom <= VisibleHeight + 0.5 || textBlock is null)
                continue;
            var lineTop = bounds.Top + textBlock.Padding.Top;
            foreach (var line in textBlock.TextLayout.TextLines)
            {
                if (lineTop >= cut)
                    return entry.AbsStart + line.FirstTextSourceIndex;
                lineTop += line.Height;
            }
        }
        return null;
    }

    /// <summary>Raises <see cref="SelectionChanged"/> when the selected range differs from the one last reported.</summary>
    private void ReportSelectionChange()
    {
        var range = SelectedRange;
        if (range == _reportedRange) return;
        _reportedRange = range;
        _changedWhileSelecting |= IsSelecting;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Ends the drag in progress, if any. When it changed the selection, <see cref="SelectionChanged"/> is
    /// raised once more, now that <see cref="IsSelecting"/> is <c>false</c>, so that a handler can wait for
    /// the final range.
    /// </summary>
    public void EndSelecting()
    {
        if (!IsSelecting) return;
        IsSelecting = false;
        if (!_changedWhileSelecting) return;
        _changedWhileSelecting = false;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    // ── Registration ─────────────────────────────────────────────────────────

    /// <summary>
    /// Registers an entry in document order.
    /// Stamps <paramref name="entry"/>.AbsStart and advances the running offset.
    /// Call after render, before user interaction.
    /// </summary>
    public void Register(IndexEntry entry)
    {
        entry.AbsStart = _totalLength;
        _entries.Add(entry);
        _totalLength += entry.PlainText.Length + entry.Separator.Length;
    }

    /// <summary>The number of registered entries.</summary>
    public int EntryCount => _entries.Count;

    /// <summary>The registered entries, in document order.</summary>
    public IReadOnlyList<IndexEntry> Entries => _entries;

    /// <summary>
    /// Removes every entry after the first <paramref name="entryCount"/>, so later registrations continue
    /// from the end of the last kept entry. A selection starting beyond the last kept entry's text is cleared,
    /// one ending beyond it ends at the end of that text (a selection starting exactly there keeps its
    /// anchor, as a drag in progress does), and the find matches in removed entries
    /// are dropped, along with the current match when it was one of them.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="entryCount"/> is negative or greater than <see cref="EntryCount"/>.
    /// </exception>
    public void TruncateTo(int entryCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(entryCount);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(entryCount, _entries.Count);
        Splice(entryCount, _entries.Count - entryCount, []);
    }

    /// <summary>
    /// Replaces the <paramref name="removeCount"/> entries from index <paramref name="start"/> with
    /// <paramref name="inserted"/> (entries registered elsewhere, such as in a scratch layer), and
    /// moves every later entry by the difference in length. A selection end in a kept entry stays on
    /// its character; one in a removed entry moves to the end of the last entry kept before them, and
    /// a selection with both ends in removed entries is cleared, unless it starts right at that end. The find matches in removed entries
    /// are dropped, along with the current match when the remaining matches no longer reach it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="start"/> or <paramref name="removeCount"/> is negative, or together they reach
    /// beyond <see cref="EntryCount"/>.
    /// </exception>
    public void Splice(int start, int removeCount, IReadOnlyList<IndexEntry> inserted)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfNegative(removeCount);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(start + removeCount, _entries.Count, nameof(removeCount));

        // Each selection end as a character of an entry, before the entries move, and the end of the
        // last entry kept before the removed ones, which the entries do not move.
        var anchor = Locate(_anchor);
        var focus = Locate(_focus);
        var keptEnd = start == 0 ? 0 : _entries[start - 1].AbsEnd;

        // Which entries were removed matters only for a selection or find matches; a streaming update, which
        // usually has neither, allocates nothing for it.
        // Stryker disable once Conditional,Logical,Equality : an empty set removes as little as none, it only costs more
        var removedEntries = removeCount > 0 && (_anchor is not null || _findMatches.Count > 0)
            ? new HashSet<IndexEntry>(_entries.Skip(start).Take(removeCount))
            : null;
        _entries.RemoveRange(start, removeCount);
        _entries.InsertRange(start, inserted);
        var offset = start == 0 ? 0 : _entries[start - 1].AbsEndWithSep;
        for (var i = start; i < _entries.Count; i++)
        {
            _entries[i].AbsStart = offset;
            // The top-level control it is part of may have moved in the document panel.
            _entries[i].DocumentIndex = -1;
            offset = _entries[i].AbsEndWithSep;
        }
        _totalLength = offset;
        // The document panel's children changed too, and the text in the selected range may have.
        _shownBlocksLayout = -1;
        _selectedText = null;

        if (_anchor is { } anchorAt && _focus is { } focusAt)
        {
            // An end at the very start of the removed entries (at 0, with none kept before them) is at
            // the kept end already, and stays there.
            var anchorRemoved = removedEntries?.Contains(anchor!.Value.Entry) == true;
            var focusRemoved = removedEntries?.Contains(focus!.Value.Entry) == true;
            if (anchorRemoved && focusRemoved && Math.Min(anchorAt, focusAt) > keptEnd)
            {
                _anchor = null;
                _focus = null;
            }
            else
            {
                _anchor = anchorRemoved ? keptEnd : anchor!.Value.Entry.AbsStart + anchor.Value.Offset;
                _focus = focusRemoved ? keptEnd : focus!.Value.Entry.AbsStart + focus.Value.Offset;
            }
        }

        if (removedEntries is not null)
            _findMatches.RemoveAll(match => removedEntries.Contains(match.Entry));
        if (CurrentFindMatch >= _findMatches.Count)
            CurrentFindMatch = -1;

        // Stryker disable once Statement : a headless test cannot see a redraw
        InvalidateVisual();
        ReportSelectionChange();
    }

    /// <summary>
    /// The entry an absolute offset falls in, and the offset from that entry's start: the first entry
    /// whose text ends at or after it, so the end of an entry's text belongs to that entry and a
    /// separator to the entry after it; the last entry for an offset beyond every entry's text.
    /// </summary>
    private (IndexEntry Entry, int Offset)? Locate(int? position)
    {
        if (position is not { } value || _entries.Count == 0)
            return null;
        int low = 0, high = _entries.Count - 1;
        while (low < high)
        {
            var mid = (low + high) / 2;
            if (_entries[mid].AbsEnd >= value)
                high = mid;
            else
                low = mid + 1;
        }
        var entry = _entries[low];
        return (entry, value - entry.AbsStart);
    }

    // ── Public selection API ──────────────────────────────────────────────────

    /// <summary>Selects all text in all registered entries.</summary>
    public void SelectAll()
    {
        if (_entries.Count == 0) return;
        _anchor = 0;
        _focus = _entries[^1].AbsEnd;   // up to (not including) trailing separator
        // Stryker disable once Statement : a headless test cannot see a redraw
        InvalidateVisual();
        ReportSelectionChange();
    }

    /// <summary>Clears selection.</summary>
    public void ClearSelection()
    {
        _anchor = null;
        _focus = null;
        // Stryker disable once Statement : a headless test cannot see a redraw
        InvalidateVisual();
        ReportSelectionChange();
    }

    /// <summary>
    /// Returns selected plain text in reading order with separators between entries. Lines are
    /// separated by <c>'\n'</c>, whatever line endings the text and copy texts it is made of use.
    /// </summary>
    public string GetSelectedText()
    {
        if (SelectedRange is not { } range) return string.Empty;
        if (_selectedText is not null && _selectedTextRange == range && HiddenEntriesAre(range, _selectedTextHidden))
            return _selectedText;

        var (selStart, selEnd) = range;
        var sb = new StringBuilder();
        var otherLineEndings = false;
        List<int>? hidden = null;
        for (int i = 0; i < _entries.Count; i++)
        {
            var entry = _entries[i];
            if (entry.AbsEndWithSep <= selStart) continue;  // entirely before selection (including separator)
            if (entry.AbsStart >= selEnd) break;              // entirely after selection
            if (IsHidden(entry))                              // e.g. the body of a collapsed alert
            {
                (hidden ??= []).Add(i);
                continue;
            }

            int localStart = Math.Max(0, selStart - entry.AbsStart);
            int localEnd = Math.Min(entry.PlainText.Length, selEnd - entry.AbsStart);
            // Stryker disable once Equality : appending no text appends nothing
            if (localEnd > localStart)
                AppendText(sb, entry, localStart, localEnd, ref otherLineEndings);

            // Append separator if selection extends into or past the separator gap
            // Stryker disable once Equality : appending an empty separator appends nothing
            if (selEnd > entry.AbsEnd && entry.Separator.Length > 0)
                Append(sb, entry.Separator, ref otherLineEndings);
        }

        // A LineBreak inline (a hard line break, or one a renderer wrote) reads as the platform's line ending,
        // and a copy text keeps whatever its renderer gave it. Replaced in place, as string.ReplaceLineEndings would.
        if (otherLineEndings)
        {
            sb.Replace("\r\n", "\n");
            foreach (var c in "\r\f\u0085\u2028\u2029")
                sb.Replace(c, '\n');
        }

        _selectedText = sb.ToString();
        _selectedTextRange = range;
        _selectedTextHidden = hidden?.ToArray() ?? [];
        return _selectedText;
    }

    /// <summary>
    /// Whether the entries in <paramref name="range"/> that are hidden now are the ones at
    /// <paramref name="indices"/>, as when the text selected in that range was built. An alert folded or
    /// unfolded since then changes the text without changing the range.
    /// </summary>
    private bool HiddenEntriesAre((int Start, int End) range, int[] indices)
    {
        var next = 0;
        for (int i = 0; i < _entries.Count; i++)
        {
            var entry = _entries[i];
            if (entry.AbsEndWithSep <= range.Start) continue;
            if (entry.AbsStart >= range.End) break;
            if (!IsHidden(entry)) continue;
            if (next == indices.Length || indices[next] != i) return false;
            next++;
        }
        return next == indices.Length;
    }

    /// <summary>
    /// Appends <paramref name="entry"/>'s text between the local offsets, substituting each
    /// embedded control with its copy text.
    /// </summary>
    private static void AppendText(StringBuilder sb, IndexEntry entry, int start, int end, ref bool otherLineEndings)
    {
        if (entry.EmbeddedText is not { } embedded)
        {
            Append(sb, entry.PlainText.AsSpan(start, end - start), ref otherLineEndings);
            return;
        }

        for (int i = start; i < end; i++)
        {
            if (embedded.TryGetValue(i, out var text)) Append(sb, text, ref otherLineEndings);
            else Append(sb, entry.PlainText.AsSpan(i, 1), ref otherLineEndings);
        }
    }

    /// <summary>Appends <paramref name="text"/>, noting whether it has line endings other than <c>'\n'</c>.</summary>
    private static void Append(StringBuilder sb, ReadOnlySpan<char> text, ref bool otherLineEndings)
    {
        otherLineEndings |= text.ContainsAny(OtherLineEndings);
        sb.Append(text);
    }

    // ── Pointer event integration ─────────────────────────────────────────────

    /// <summary>
    /// Called by <see cref="MarkdownViewer"/> when a left-button press is detected.
    /// <paramref name="posInLayer"/> is the pointer position in this control's coordinate space.
    /// Clears previous selection and records the new anchor. The second press of a double-click
    /// (<paramref name="clickCount"/> 2) selects the word under the pointer, and a further one its paragraph
    /// (see <see cref="UnitAround"/>).
    /// </summary>
    public void OnPointerPressed(Point posInLayer, int clickCount = 1)
    {
        ClearSelection();
        if (HitTestPosition(posInLayer) is { } hit)
            StartAt(hit, clickCount);
    }

    /// <summary>Whether a press has set where a selection starts (a drag from there selects).</summary>
    internal bool HasAnchor => _anchor is not null;

    /// <summary>
    /// Called by <see cref="MarkdownViewer"/> for a press beside the text that no control in the document took:
    /// clears the selection and starts the next one at the text position nearest to <paramref name="posInLayer"/>
    /// (see <see cref="NearestOffset"/>), or selects the word or paragraph there, as
    /// <see cref="OnPointerPressed"/> does. Returns <c>false</c> when there is no text to start at.
    /// </summary>
    public bool OnPointerPressedBesideText(Point posInLayer, int clickCount = 1)
    {
        ClearSelection();
        if (NearestPosition(posInLayer) is not { } hit) return false;
        StartAt(hit, clickCount);
        return true;
    }

    /// <summary>
    /// Starts the selection at <paramref name="hit"/>: an empty one at its offset after a single click, the
    /// word or the paragraph of its character after a double or a triple one.
    /// </summary>
    private void StartAt(HitPosition hit, int clickCount)
    {
        _unit = clickCount switch
        {
            <= 1 => SelectionUnit.Character,
            2 => SelectionUnit.Word,
            _ => SelectionUnit.Paragraph,
        };
        if (_unit == SelectionUnit.Character)
        {
            _anchor = hit.Offset;
            _focus = hit.Offset;
            return;
        }

        _pressedUnit = UnitAround(hit.Character, _unit);
        _anchor = _pressedUnit.Start;
        _focus = _pressedUnit.End;
        // Stryker disable once Statement : a headless test cannot see a redraw
        InvalidateVisual();
        ReportSelectionChange();
    }

    /// <summary>
    /// Updates the focus end of selection during a drag.
    /// <paramref name="posInLayer"/> is the pointer position in this control's coordinate space.
    /// After a double or a triple click, the selection keeps the word or paragraph it selected and grows a whole
    /// word or paragraph at a time, as in a browser.
    /// </summary>
    public void OnPointerMoved(Point posInLayer)
    {
        if (_anchor is null) return;
        IsSelecting = true;
        // Stryker disable once NullCoalescing : over text, the nearest position is the one under the pointer
        if ((HitTestPosition(posInLayer) ?? NearestPosition(posInLayer)) is not { } hit) return;
        // Past the unit the press selected, the selection takes in the whole unit under the pointer.
        if (_unit == SelectionUnit.Character)
            _focus = hit.Offset;
        else if (hit.Character >= _pressedUnit.End)
            (_anchor, _focus) = (_pressedUnit.Start, UnitAround(hit.Character, _unit).End);
        else if (hit.Character < _pressedUnit.Start)
            (_anchor, _focus) = (_pressedUnit.End, UnitAround(hit.Character, _unit).Start);
        else
            (_anchor, _focus) = (_pressedUnit.Start, _pressedUnit.End);
        // Stryker disable once Statement : a headless test cannot see a redraw
        InvalidateVisual();
        ReportSelectionChange();
    }

    // ── Words and paragraphs ──────────────────────────────────────────────────

    /// <summary>What a press selects at a time.</summary>
    private enum SelectionUnit { Character, Word, Paragraph }

    /// <summary>
    /// The range of the word or paragraph (<paramref name="unit"/>) that the character at absolute offset
    /// <paramref name="character"/> is part of, in its entry. A paragraph is the entry's text between line breaks
    /// (a line, in a code block). A word is a run of word characters (see <see cref="IsWordAt"/>), a run of
    /// spaces, or a single other character. Between entries, an empty range there.
    /// </summary>
    private (int Start, int End) UnitAround(int character, SelectionUnit unit)
    {
        if (Locate(character) is not var (entry, local) || local < 0 || local >= entry.PlainText.Length)
            return (character, character);

        var text = entry.PlainText;
        var (start, end) = unit == SelectionUnit.Paragraph ? LineAround(text, local) : WordAround(text, local);
        return (entry.AbsStart + start, entry.AbsStart + end);
    }

    /// <summary>The line of <paramref name="text"/> that the character at <paramref name="index"/> is in, or ends.</summary>
    private static (int Start, int End) LineAround(string text, int index)
    {
        var start = text.AsSpan(0, index).LastIndexOfAny(LineBreaks) + 1;
        var end = text.AsSpan(index).IndexOfAny(LineBreaks);
        return (start, end < 0 ? text.Length : index + end);
    }

    /// <summary>The word, run of spaces or single character of <paramref name="text"/> at <paramref name="index"/>.</summary>
    private static (int Start, int End) WordAround(string text, int index)
    {
        // A hit inside a surrogate pair is on the pair.
        // Stryker disable once Equality : the low surrogate of a pair is never the first character
        if (index > 0 && char.IsLowSurrogate(text[index]) && char.IsHighSurrogate(text[index - 1]))
            index--;

        Func<string, int, bool> inRun;
        if (IsWordAt(text, index))
            inRun = IsWordAt;
        else if (IsSpaceAt(text, index))
            inRun = IsSpaceAt;
        else
            return (index, index + RuneLengthAt(text, index));

        var start = index;
        while (start > 0)
        {
            // Stryker disable once Equality : the low surrogate of a pair is never the first character
            var previous = start - (start > 1 && char.IsLowSurrogate(text[start - 1]) && char.IsHighSurrogate(text[start - 2]) ? 2 : 1);
            if (!inRun(text, previous)) break;
            start = previous;
        }
        var end = index;
        while (end < text.Length && inRun(text, end))
            end += RuneLengthAt(text, end);
        return (start, end);
    }

    private static int RuneLengthAt(string text, int index) =>
        Rune.DecodeFromUtf16(text.AsSpan(index), out _, out var length) == OperationStatus.Done ? length : 1;

    /// <summary>
    /// Whether the character at <paramref name="index"/> is part of a word: a word character (as for Find's whole
    /// words, plus combining marks), an apostrophe between two letters ("don't"), or a dot or a comma between two
    /// digits ("3.14", "1,000").
    /// </summary>
    private static bool IsWordAt(string text, int index)
    {
        Rune.DecodeFromUtf16(text.AsSpan(index), out var rune, out var length);
        if (IsWordCharacter(rune) || Rune.GetUnicodeCategory(rune)
                is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.SpacingCombiningMark)
            return true;

        Func<Rune, bool> joins = rune.Value switch
        {
            '\'' or '\u2019' => Rune.IsLetter,
            '.' or ',' => Rune.IsDigit,
            _ => _ => false,
        };
        return Rune.DecodeLastFromUtf16(text.AsSpan(0, index), out var before, out _) == OperationStatus.Done && joins(before)
            && Rune.DecodeFromUtf16(text.AsSpan(index + length), out var after, out _) == OperationStatus.Done && joins(after);
    }

    /// <summary>Whether the character at <paramref name="index"/> is a space, other than a line break.</summary>
    private static bool IsSpaceAt(string text, int index) =>
        char.IsWhiteSpace(text[index]) && !LineBreaks.Contains(text[index]);

    // The characters a paragraph's text breaks lines at: '\n', from a hard line break or in code, and the others a
    // renderer may have written.
    private static readonly SearchValues<char> LineBreaks = SearchValues.Create("\n\v\r\f\u0085\u2028\u2029");

    // ── Hit testing ───────────────────────────────────────────────────────────

    /// <summary>
    /// A position in the document: <see cref="Offset"/>, the absolute offset between characters nearest to a point
    /// (where a selection starts or ends), and <see cref="Character"/>, the absolute offset of the character
    /// under or nearest to it (what a double-click selects the word of).
    /// </summary>
    private readonly record struct HitPosition(int Offset, int Character);

    /// <summary>
    /// Returns the absolute char offset at <paramref name="posInLayer"/>, or null if no entry
    /// was hit. Used for selection anchor/focus.
    /// </summary>
    public int? HitTestOffset(Point posInLayer) => HitTestPosition(posInLayer)?.Offset;

    /// <summary>The position at <paramref name="posInLayer"/>, or null if no entry was hit.</summary>
    private HitPosition? HitTestPosition(Point posInLayer)
    {
        var (first, end) = EntriesAcross(posInLayer.Y, posInLayer.Y);
        for (var i = first; i < end; i++)
        {
            var entry = _entries[i];
            // A hidden entry keeps the bounds of its last layout, which may lie anywhere.
            if (IsHidden(entry)) continue;

            // Entries are in document order (top to bottom). Once cached bounds show
            // we've passed the pointer's Y, no further entry can match.
            // Stryker disable once Statement : the entries further down do not contain the point either; this only stops early
            if (entry.CachedBounds is { } b && b.Top > posInLayer.Y)
                break;

            var localPos = ToLocalPos(entry, posInLayer);
            if (localPos is null) continue;

            // A block control is a single position: its top half is before it, its bottom half after.
            if (entry.TextBlock is not { } textBlock)
                // Stryker disable once Equality : which side the exact middle falls on is arbitrary
                return new HitPosition(entry.AbsStart + (localPos.Value.Y < entry.Element.Bounds.Height / 2 ? 0 : 1), entry.AbsStart);

            var textPos = new Point(localPos.Value.X - textBlock.Padding.Left,
                                    localPos.Value.Y - textBlock.Padding.Top);
            return ToPosition(entry, textBlock.TextLayout.HitTestPoint(textPos));
        }
        return null;
    }

    /// <summary>The position of a hit test of <paramref name="entry"/>'s text.</summary>
    private static HitPosition ToPosition(IndexEntry entry, TextHitTestResult hit) =>
        new(entry.AbsStart + hit.TextPosition, entry.AbsStart + hit.CharacterHit.FirstCharacterIndex);

    /// <summary>
    /// The text position nearest to <paramref name="posInLayer"/>, for a press or drag beside the text, as in a
    /// browser: beside a line, its start or end (the entry on that height nearest to the pointer, e.g. of
    /// several table cells); in a gap between blocks, the end of the text above or the start of the text below,
    /// whichever is closer (above on a tie); above or below all text, the document's start or end. Only the
    /// top-level blocks next to the pointer are looked at. <c>null</c> when no entry has been laid out.
    /// </summary>
    internal int? NearestOffset(Point posInLayer) => NearestPosition(posInLayer)?.Offset;

    /// <summary>
    /// The position nearest to <paramref name="posInLayer"/>, as <see cref="NearestOffset"/> finds it, with the
    /// character on that side: the line's first or last one, the last one of the text above or the first one
    /// of the text below.
    /// </summary>
    private HitPosition? NearestPosition(Point posInLayer)
    {
        var y = posInLayer.Y;
        var (first, end) = EntriesNear(y);
        IndexEntry? beside = null, above = null, below = null;
        double besideDistance = double.PositiveInfinity, aboveDistance = double.PositiveInfinity, belowDistance = double.PositiveInfinity;
        for (var i = first; i < end; i++)
        {
            var entry = _entries[i];
            if (IsHidden(entry) || !EnsureBounds(entry)) continue;

            var bounds = entry.CachedClip!.Value;
            if (y >= bounds.Top && y <= bounds.Bottom)
            {
                var distance = Math.Max(0, Math.Max(bounds.Left - posInLayer.X, posInLayer.X - bounds.Right));
                // Stryker disable once Equality : which of two entries as near a press goes to is arbitrary
                if (distance < besideDistance)
                    (beside, besideDistance) = (entry, distance);
            }
            // In document order, the last entry above ends the text above and the first one below starts the text
            // below, whichever ends lowest or starts highest (e.g. of the cells of a table row, whatever their heights).
            // Stryker disable once Equality : a pointer on an entry's bottom edge is beside it
            else if (bounds.Bottom < y)
            {
                above = entry;
                aboveDistance = Math.Min(aboveDistance, y - bounds.Bottom);
            }
            else
            {
                below ??= entry;
                belowDistance = Math.Min(belowDistance, bounds.Top - y);
            }
        }

        if (beside is not null)
            return PositionBeside(beside, posInLayer);
        // Stryker disable once Equality : which side an exactly centred press falls on is arbitrary
        if ((above is not null && aboveDistance <= belowDistance) || below is null)
            return above is null ? null : new HitPosition(above.AbsEnd, Math.Max(above.AbsStart, above.AbsEnd - 1));
        return new HitPosition(below.AbsStart, below.AbsStart);
    }

    /// <summary>The position in <paramref name="entry"/> on the pointer's height nearest to it.</summary>
    private static HitPosition PositionBeside(IndexEntry entry, Point posInLayer)
    {
        var bounds = entry.CachedBounds!.Value;
        if (entry.TextBlock is not { } textBlock)
            // Stryker disable once Equality : which side the exact middle falls on is arbitrary
            return new HitPosition(entry.AbsStart + (posInLayer.Y - bounds.Top < bounds.Height / 2 ? 0 : 1), entry.AbsStart);

        // Clamped into the block's content width, the hit test gives the start or end of the line on that height.
        var layout = textBlock.TextLayout;
        // Stryker disable Arithmetic : past the content's right edge or below its last line, the hit test gives the same position
        var width = Math.Max(0, bounds.Width - textBlock.Padding.Left - textBlock.Padding.Right);
        var height = Math.Max(0, layout.Height - 1);
        // Stryker restore Arithmetic
        var x = Math.Clamp(posInLayer.X - bounds.Left - textBlock.Padding.Left, 0, width);
        var y = Math.Clamp(posInLayer.Y - bounds.Top - textBlock.Padding.Top, 0, height);
        return ToPosition(entry, layout.HitTestPoint(new Point(x, y)));
    }

    /// <summary>
    /// The entries of the top-level blocks next to <paramref name="y"/>: the block it is in, or the blocks just
    /// above and below the gap it is in (only one of them above or below all blocks). Every entry without a
    /// document.
    /// </summary>
    private (int First, int End) EntriesNear(double y)
    {
        if (Document is null)
            return (0, _entries.Count);

        var blocks = ShownBlocks();
        if (blocks.Count == 0)
            return (0, 0);

        // Stryker disable Equality,Conditional : looking at more blocks finds the same text, this only looks at fewer
        var next = FirstIndex(blocks, block => block.Bottom >= y);
        var top = next > 0 ? blocks[next - 1].Top : blocks[0].Top;
        var bottom = next < blocks.Count ? blocks[next].Bottom : blocks[^1].Bottom;
        // Stryker restore Equality,Conditional
        return EntriesAcross(top, bottom);
    }

    /// <summary>
    /// Returns the <see cref="IndexEntry"/> whose element bounds contain
    /// <paramref name="posInLayer"/>, or null. Used for hyperlink hit-testing.
    /// </summary>
    public IndexEntry? HitTestEntry(Point posInLayer)
    {
        var (first, end) = EntriesAcross(posInLayer.Y, posInLayer.Y);
        for (var i = first; i < end; i++)
        {
            var entry = _entries[i];
            if (IsHidden(entry)) continue;

            // Stryker disable once Statement : the entries further down do not contain the point either; this only stops early
            if (entry.CachedBounds is { } b && b.Top > posInLayer.Y)
                break;

            if (ToLocalPos(entry, posInLayer) is not null)
                return entry;
        }
        return null;
    }

    // ── Rendering ────────────────────────────────────────────────────────────

    public override void Render(DrawingContext context)
    {
        // Matches first, so a selection over a match still shows.
        RenderFindMatches(context);
        RenderSelection(context);
    }

    private void RenderSelection(DrawingContext context)
    {
        if (_anchor is null || _focus is null) return;
        int selStart = Math.Min(_anchor.Value, _focus.Value);
        int selEnd = Math.Max(_anchor.Value, _focus.Value);
        if (selStart == selEnd) return;

        var (first, end) = EntriesInView();
        for (var i = first; i < end; i++)
        {
            var entry = _entries[i];
            if (entry.AbsEnd <= selStart) continue;
            if (entry.AbsStart >= selEnd) break;
            if (IsHidden(entry)) continue;

            if (!EnsureBounds(entry)) continue;
            var bounds = entry.CachedBounds!.Value;

            // Only the visible part of an entry is highlighted, e.g. not the lines of a code block
            // scrolled out of its maximum height, which would otherwise paint over its neighbours.
            using var clip = entry.CachedClip != bounds
                ? context.PushClip(entry.CachedClip!.Value)
                : (DrawingContext.PushedState?)null;

            // A local, not a pattern variable: Stryker drops every mutant of a method where one leaves it unassigned.
            var textBlock = entry.TextBlock;
            if (textBlock is null)
            {
                context.DrawRectangle(SelectionBrush, null, bounds);
                continue;
            }

            var textOrigin = bounds.TopLeft + new Vector(textBlock.Padding.Left, textBlock.Padding.Top);
            int localStart = Math.Max(0, selStart - entry.AbsStart);
            int localEnd = Math.Min(entry.PlainText.Length, selEnd - entry.AbsStart);
            int length = localEnd - localStart;
            if (length <= 0) continue;

            foreach (var rect in textBlock.TextLayout.HitTestTextRange(localStart, length))
                context.DrawRectangle(SelectionBrush, null, rect.Translate(textOrigin));
        }
    }

    private void RenderFindMatches(DrawingContext context)
    {
        var isDark = ActualThemeVariant == ThemeVariant.Dark;
        var matchBrush = FindMatchBrush ?? (isDark ? DarkFindMatchBrush : LightFindMatchBrush);
        var currentBrush = CurrentFindMatchBrush ?? (isDark ? DarkCurrentFindMatchBrush : LightCurrentFindMatchBrush);

        // Matches are in entry order, so those of the entries in view are found by their entry's offset.
        var (firstEntry, endEntry) = EntriesInView();
        if (firstEntry >= endEntry) return;
        var fromOffset = _entries[firstEntry].AbsStart;
        var toOffset = _entries[endEntry - 1].AbsStart;
        var first = FirstIndex(_findMatches, match => match.Entry.AbsStart >= fromOffset);
        for (int i = first; i < _findMatches.Count; i++)
        {
            var (entry, start, length) = _findMatches[i];
            if (entry.AbsStart > toOffset) break;
            // A match in hidden content (e.g. the body of a collapsed alert) is counted, not drawn.
            if (IsHidden(entry) || !EnsureBounds(entry)) continue;
            var bounds = entry.CachedBounds!.Value;

            using var clip = entry.CachedClip != bounds
                ? context.PushClip(entry.CachedClip!.Value)
                : (DrawingContext.PushedState?)null;

            var textBlock = entry.TextBlock!;
            var textOrigin = bounds.TopLeft + new Vector(textBlock.Padding.Left, textBlock.Padding.Top);
            var brush = i == CurrentFindMatch ? currentBrush : matchBrush;
            foreach (var rect in textBlock.TextLayout.HitTestTextRange(start, length))
            {
                var highlight = rect.Translate(textOrigin);
                context.DrawRectangle(brush, null, highlight);

                // The highlight is opaque, so the text it covers is drawn again on top of it, in its own colours.
                using (context.PushClip(highlight))
                    DrawLines(context, textBlock.TextLayout, textOrigin, highlight);
            }
        }
    }

    /// <summary>
    /// Draws the lines of <paramref name="layout"/> that cross <paramref name="area"/>, where
    /// <see cref="TextLayout.Draw"/> would draw them from <paramref name="origin"/>.
    /// </summary>
    private static void DrawLines(DrawingContext context, TextLayout layout, Point origin, Rect area)
    {
        var y = origin.Y;
        foreach (var line in layout.TextLines)
        {
            if (y < area.Bottom && y + line.Height > area.Top)
                line.Draw(context, new Point(origin.X, y));
            y += line.Height;
        }
    }

    // ── Find ──────────────────────────────────────────────────────────────────

    /// <summary>The matches of the last <see cref="Find"/>, in document order.</summary>
    public IReadOnlyList<FindMatch> FindMatches => _findMatches;

    /// <summary>
    /// The index in <see cref="FindMatches"/> of the current match, drawn with
    /// <see cref="CurrentFindMatchBrush"/>; -1 when there is none.
    /// </summary>
    public int CurrentFindMatch
    {
        get;
        set
        {
            field = value;
            InvalidateVisual();
        }
    } = -1;

    /// <summary>
    /// Finds every occurrence of <paramref name="text"/>, which must not be empty, in the registered
    /// text, replacing the previous matches, and leaves no current match. Returns the number of matches.
    /// A match never spans two entries. Neither a block control nor a list item's marker is searched, and
    /// an embedded control is a U+FFFC placeholder in its entry's text, so copy texts are never matched.
    /// Hidden entries (e.g. the body of a collapsed alert) are searched like the others.
    /// </summary>
    /// <param name="text">The text to find.</param>
    /// <param name="options">How to compare.</param>
    /// <param name="fromEntry">
    /// The first entry to search: the matches in the entries before it are kept as they are, for entries that have not
    /// changed since the last search with the same text and options (after a streaming update, the entries it kept).
    /// </param>
    public int Find(string text, MarkdownFindOptions options, int fromEntry = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(fromEntry);
        if (fromEntry == 0)
            _findMatches.Clear();
        else
        {
            // Matches are in entry order, so those from fromEntry on come last.
            var kept = _findMatches.Count;
            var searched = new HashSet<IndexEntry>(_entries.Skip(fromEntry));
            while (kept > 0 && searched.Contains(_findMatches[kept - 1].Entry))
                kept--;
            _findMatches.RemoveRange(kept, _findMatches.Count - kept);
        }
        var comparison = options.HasFlag(MarkdownFindOptions.MatchCase)
            ? StringComparison.Ordinal
            : StringComparison.OrdinalIgnoreCase;
        var wholeWord = options.HasFlag(MarkdownFindOptions.WholeWord);

        for (var i = fromEntry; i < _entries.Count; i++)
        {
            var entry = _entries[i];
            if (entry.TextBlock is null || entry.IsMarker) continue;

            var plainText = entry.PlainText;
            var start = plainText.IndexOf(text, comparison);
            while (start >= 0)
            {
                var end = start + text.Length;
                if (wholeWord && !IsWholeWord(plainText, start, end))
                {
                    // A later occurrence may overlap this one, e.g. "a-a" at the end of "xa-a-a".
                    start = plainText.IndexOf(text, start + 1, comparison);
                    continue;
                }
                _findMatches.Add(new FindMatch(entry, start, text.Length));
                start = plainText.IndexOf(text, end, comparison);
            }
        }

        CurrentFindMatch = -1;
        return _findMatches.Count;
    }

    /// <summary>Removes every find match.</summary>
    public void ClearFind()
    {
        _findMatches.Clear();
        CurrentFindMatch = -1;
    }

    /// <summary>
    /// Returns <c>true</c> when the characters just before <paramref name="start"/> and at
    /// <paramref name="end"/> in <paramref name="text"/> are not word characters.
    /// </summary>
    private static bool IsWholeWord(string text, int start, int end)
    {
        // Nothing to decode, at either end of the text, gives the replacement character, which is not a
        // word character, so the ends of the text are word boundaries.
        Rune.DecodeLastFromUtf16(text.AsSpan(0, start), out var before, out _);
        Rune.DecodeFromUtf16(text.AsSpan(end), out var after, out _);
        return !IsWordCharacter(before) && !IsWordCharacter(after);
    }

    private static bool IsWordCharacter(Rune rune) => Rune.IsLetterOrDigit(rune) || rune.Value == '_';

    // ── Test helpers ──────────────────────────────────────────────────────────

    /// <summary>Directly sets anchor and focus as absolute offsets. For unit tests only.</summary>
    internal void SetSelectionForTest(int start, int end)
    {
        _anchor = start;
        _focus = end;
        ReportSelectionChange();
    }

    /// <summary>The anchor and focus as absolute offsets, <c>null</c> when nothing is selected. For unit tests only.</summary>
    internal (int? Anchor, int? Focus) SelectionForTest => (_anchor, _focus);

    // ── Private helpers ───────────────────────────────────────────────────────

    /// <summary>
    /// Returns <c>true</c> when the entry's element, or one of its ancestors in the document, is hidden
    /// (<see cref="Visual.IsVisible"/> off), as the body of a collapsed alert is. Hidden entries are neither
    /// hit-tested, highlighted nor copied. Ancestors above the document (the viewer itself, e.g. on an
    /// inactive tab) are not considered, so a hidden viewer can still copy its selection.
    /// </summary>
    public bool IsHidden(IndexEntry entry)
    {
        var documentRoot = this.GetVisualParent();
        for (Visual? visual = entry.Element; visual is not null && visual != documentRoot; visual = visual.GetVisualParent())
        {
            if (!visual.IsVisible)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Returns <paramref name="posInLayer"/> in the entry's element local coordinate space,
    /// or null if the point is outside the element's visible bounds.
    /// </summary>
    private Point? ToLocalPos(IndexEntry entry, Point posInLayer)
    {
        if (!EnsureBounds(entry)) return null;
        if (!entry.CachedClip!.Value.Contains(posInLayer)) return null;
        return posInLayer - entry.CachedBounds!.Value.TopLeft;
    }

    /// <summary>
    /// Fills <see cref="IndexEntry.CachedBounds"/> and <see cref="IndexEntry.CachedClip"/> when
    /// they are not cached yet, so subsequent calls avoid a full visual-tree transform
    /// walk. Returns <c>false</c> when the entry's element is not in the layer's visual tree.
    /// </summary>
    private bool EnsureBounds(IndexEntry entry)
    {
        if (entry.CachedBounds is not null) return true;

        if (entry.Element.BoundsIn(this) is not { } bounds) return false;

        var clip = bounds;
        var documentRoot = this.GetVisualParent();
        for (var visual = entry.Element.GetVisualParent(); visual is not null && visual != documentRoot; visual = visual.GetVisualParent())
        {
            if (visual.ClipToBounds && visual.BoundsIn(this) is { } visualBounds)
                clip = clip.Intersect(visualBounds);
        }

        entry.CacheBounds(this, bounds, clip);
        return true;
    }

    /// <summary>The entries that may be in view: see <see cref="EntriesAcross"/>.</summary>
    private (int First, int End) EntriesInView() =>
        _viewport is { } viewport ? EntriesAcross(viewport.Top, viewport.Bottom) : (0, _entries.Count);

    /// <summary>
    /// The range of entries that may cross the band from <paramref name="top"/> to <paramref name="bottom"/>
    /// in the layer: those of the top-level controls of <see cref="Document"/> shown across it, found by
    /// binary search since both are in document order. Every entry when the layer has no document, or when an
    /// entry in the way is not part of it.
    /// </summary>
    private (int First, int End) EntriesAcross(double top, double bottom)
    {
        var all = (0, _entries.Count);
        if (Document is null)
            return all;

        var blocks = ShownBlocks();
        // Stryker disable Equality : a block that only touches the band has nothing in it
        var firstBlock = FirstIndex(blocks, block => block.Bottom >= top);
        var endBlock = FirstIndex(blocks, block => block.Top > bottom);
        // Stryker restore Equality
        if (firstBlock >= endBlock)
            return (0, 0);

        var fromIndex = blocks[firstBlock].Index;
        var toIndex = blocks[endBlock - 1].Index;
        var unplaced = false;
        int IndexOf(IndexEntry entry)
        {
            var index = DocumentIndexOf(entry);
            // Stryker disable once Assignment,Statement : entries are registered in order, so one outside the document comes after its entries, where the range found reaches it anyway
            unplaced |= index < 0;
            return index;
        }
        var first = FirstIndex(_entries, entry => IndexOf(entry) >= fromIndex);
        var end = FirstIndex(_entries, entry => IndexOf(entry) > toIndex);
        return unplaced ? all : (first, end);
    }

    /// <summary>The children of <see cref="Document"/> shown in the last layout pass, with their extent in the layer.</summary>
    private List<(int Index, double Top, double Bottom)> ShownBlocks()
    {
        // Stryker disable once all : finding the blocks again finds the same blocks
        if (_shownBlocksLayout == LayoutCount)
            return _shownBlocks;

        _shownBlocks.Clear();
        var document = Document!;
        // The document panel and the layer share their parent, so only their offset in it differs.
        var offset = document.Bounds.Top - Bounds.Top;
        for (var i = 0; i < document.Children.Count; i++)
        {
            var child = document.Children[i];
            // A block a virtualizing panel left out keeps the bounds it had when it was last laid out.
            if (child.IsVisible && child.GetVisualParent() == document)
                _shownBlocks.Add((i, child.Bounds.Top + offset, child.Bounds.Bottom + offset));
        }
        // Stryker disable once all : finding the blocks again finds the same blocks
        _shownBlocksLayout = LayoutCount;
        return _shownBlocks;
    }

    /// <summary>
    /// The index among the children of <see cref="Document"/> of the top-level control <paramref name="entry"/>
    /// is part of, or <c>-1</c> when it is not part of one (yet).
    /// </summary>
    private int DocumentIndexOf(IndexEntry entry)
    {
        // Stryker disable once all : finding the index again finds the same index
        if (entry.DocumentIndex >= 0)
            return entry.DocumentIndex;

        // The child of Document the entry is in, which a virtualizing panel may have left out of the visual tree.
        Visual visual = entry.Element;
        while (visual.GetVisualParent() is { } parent && parent != Document)
            visual = parent;
        if (visual is Control child)
            entry.DocumentIndex = Document!.Children.IndexOf(child);
        return entry.DocumentIndex;
    }

    /// <summary>The index of the first item of <paramref name="items"/> that satisfies <paramref name="predicate"/>, which is false then true along them.</summary>
    private static int FirstIndex<T>(IReadOnlyList<T> items, Func<T, bool> predicate)
    {
        int low = 0, high = items.Count;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (predicate(items[middle]))
                high = middle;
            else
                low = middle + 1;
        }
        return low;
    }
}
