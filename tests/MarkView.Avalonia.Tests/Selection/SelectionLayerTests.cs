using Avalonia;
using Avalonia.Controls;
using MarkView.Avalonia.Rendering;
using Xunit;

namespace MarkView.Avalonia.Tests.Selection;

// Note: tests here use [Fact] rather than [AvaloniaFact] intentionally.
// All tested methods (Register, SelectAll, ClearSelection, GetSelectedText,
// SetSelectionForTest, OnPointerPressed, OnPointerMoved) are pure data/string
// logic that never touches the visual tree or TextLayout. Using [AvaloniaFact]
// routes tests through AvaloniaTestRunner / HeadlessUnitTestSession, whose
// cleanup phase can resume on a different thread in xUnit v3's async lifecycle,
// causing sporadic Dispatcher.VerifyAccess() failures. Plain [Fact] avoids
// that entirely without losing any test coverage.
public class SelectionLayerTests
{
    // ── SelectAll / ClearSelection ────────────────────────────────────────────

    [Fact]
    public void SelectAll_covers_all_registered_entries()
    {
        var layer = new DocumentSelectionLayer();
        layer.Register(new IndexEntry(MakeBlock("Hello"), "Hello", "\n"));
        layer.Register(new IndexEntry(MakeBlock("World"), "World", "\n"));

        layer.SelectAll();

        // SelectAll ends at AbsEnd of last entry (before trailing separator)
        Assert.Equal("Hello\nWorld", layer.GetSelectedText());
    }

    [Fact]
    public void ClearSelection_returns_empty_text()
    {
        var layer = new DocumentSelectionLayer();
        layer.Register(new IndexEntry(MakeBlock("Hello"), "Hello", "\n"));
        layer.SelectAll();
        layer.ClearSelection();

        Assert.Equal(string.Empty, layer.GetSelectedText());
    }

    // ── Single-entry selection ────────────────────────────────────────────────

    [Fact]
    public void GetSelectedText_single_entry_partial()
    {
        var layer = new DocumentSelectionLayer();
        layer.Register(new IndexEntry(MakeBlock("Hello World"), "Hello World", "\n"));

        // AbsStart=0, select chars 0..5 = "Hello"
        layer.SetSelectionForTest(0, 5);

        Assert.Equal("Hello", layer.GetSelectedText());
    }

    [Fact]
    public void GetSelectedText_empty_when_anchor_equals_focus()
    {
        var layer = new DocumentSelectionLayer();
        layer.Register(new IndexEntry(MakeBlock("Hello"), "Hello", "\n"));

        layer.SetSelectionForTest(2, 2);

        Assert.Equal(string.Empty, layer.GetSelectedText());
    }

    // ── Cross-entry selection ─────────────────────────────────────────────────

    [Fact]
    public void GetSelectedText_cross_entry_with_newline_separator()
    {
        // "Hello\n" = offsets 0-5 text, 5 = '\n' separator
        // "World"   = offsets 6-10
        var layer = new DocumentSelectionLayer();
        layer.Register(new IndexEntry(MakeBlock("Hello"), "Hello", "\n"));
        layer.Register(new IndexEntry(MakeBlock("World"), "World", "\n"));

        // select from offset 3 ("lo") through offset 9 ("Wor")
        layer.SetSelectionForTest(3, 9);

        Assert.Equal("lo\nWor", layer.GetSelectedText());
    }

    [Fact]
    public void GetSelectedText_cross_entry_excludes_separator_when_focus_before_separator()
    {
        // "Hello\n" = 0-5 text; separator at 5
        // "World"   = 6-10
        var layer = new DocumentSelectionLayer();
        layer.Register(new IndexEntry(MakeBlock("Hello"), "Hello", "\n"));
        layer.Register(new IndexEntry(MakeBlock("World"), "World", "\n"));

        // select exactly "Hello" (0..5) — focus is at AbsEnd of first entry, before separator
        layer.SetSelectionForTest(0, 5);

        Assert.Equal("Hello", layer.GetSelectedText());
    }

    // ── Table cell selection (tab separator) ─────────────────────────────────

    [Fact]
    public void GetSelectedText_table_row_uses_tab_separator()
    {
        // Cells in one row: "Alice"\t"30"\n
        // Offsets: Alice=0..4(text), 5='\t'; 30=6..7(text), 8='\n'
        var layer = new DocumentSelectionLayer();
        layer.Register(new IndexEntry(MakeBlock("Alice"), "Alice", "\t"));
        layer.Register(new IndexEntry(MakeBlock("30"), "30", "\n"));

        layer.SelectAll(); // selects 0..7 (AbsEnd of last entry = 7)

        Assert.Equal("Alice\t30", layer.GetSelectedText());
    }

    [Fact]
    public void GetSelectedText_cross_table_rows()
    {
        // Row 1: "Alice"\t"30"\n  → offsets 0..4, 6..7, newline at 8
        // Row 2: "Bob"\t"25"\n    → offsets 9..11, 13..14
        var layer = new DocumentSelectionLayer();
        layer.Register(new IndexEntry(MakeBlock("Alice"), "Alice", "\t"));
        layer.Register(new IndexEntry(MakeBlock("30"), "30", "\n"));
        layer.Register(new IndexEntry(MakeBlock("Bob"), "Bob", "\t"));
        layer.Register(new IndexEntry(MakeBlock("25"), "25", "\n"));

        layer.SelectAll();

        Assert.Equal("Alice\t30\nBob\t25", layer.GetSelectedText());
    }

    [Fact]
    public void GetSelectedText_partial_table_second_column()
    {
        // Row 1: Alice(0-4)\t(5) 30(6-7)\n(8)
        var layer = new DocumentSelectionLayer();
        layer.Register(new IndexEntry(MakeBlock("Alice"), "Alice", "\t"));
        layer.Register(new IndexEntry(MakeBlock("30"), "30", "\n"));

        // Select only "30" (offsets 6..8, which is AbsStart=6, AbsEnd=8)
        layer.SetSelectionForTest(6, 8);

        Assert.Equal("30", layer.GetSelectedText());
    }

    [Fact]
    public void GetSelectedText_empty_middle_cell_preserves_tab()
    {
        // Table row: "A" | "" | "C" with tab separators
        // AbsStart: A=0, empty=2, C=3
        var layer = new DocumentSelectionLayer();
        layer.Register(new IndexEntry(MakeBlock("A"), "A", "\t")); // AbsStart=0, AbsEnd=1, AbsEndWithSep=2
        layer.Register(new IndexEntry(MakeBlock(""), "", "\t")); // AbsStart=2, AbsEnd=2, AbsEndWithSep=3
        layer.Register(new IndexEntry(MakeBlock("C"), "C", "\n")); // AbsStart=3, AbsEnd=4, AbsEndWithSep=5

        layer.SelectAll(); // selects 0..4 (AbsEnd of last entry)

        Assert.Equal("A\t\tC", layer.GetSelectedText());
    }

    // ── Reversed selection (focus before anchor) ──────────────────────────────

    [Fact]
    public void GetSelectedText_reversed_selection_same_as_forward()
    {
        var layer = new DocumentSelectionLayer();
        layer.Register(new IndexEntry(MakeBlock("Hello"), "Hello", "\n"));
        layer.Register(new IndexEntry(MakeBlock("World"), "World", "\n"));

        // anchor > focus — should produce same result as 3..9 forward
        layer.SetSelectionForTest(9, 3);

        Assert.Equal("lo\nWor", layer.GetSelectedText());
    }

    // ── AbsStart stamping ─────────────────────────────────────────────────────

    [Fact]
    public void Register_stamps_AbsStart_on_entries()
    {
        var layer = new DocumentSelectionLayer();
        var e1 = new IndexEntry(MakeBlock("Hi"), "Hi", "\n"); // 0..1, sep='\n' → next=3
        var e2 = new IndexEntry(MakeBlock("There"), "There", "\n"); // 3..7

        layer.Register(e1);
        layer.Register(e2);

        Assert.Equal(0, e1.AbsStart);
        Assert.Equal(3, e2.AbsStart); // "Hi"(2) + "\n"(1) = 3
    }

    // ── Line endings ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData("a\r\nb", "a\nb")]
    [InlineData("a\rb\fc", "a\nb\nc")]
    [InlineData("a\u0085b\u2028c\u2029d", "a\nb\nc\nd")]
    [InlineData("a\nb", "a\nb")]
    public void Copied_text_has_only_line_feeds(string text, string copied)
    {
        var layer = new DocumentSelectionLayer();
        layer.Register(new IndexEntry(MakeBlock(text), text, "\n"));

        layer.SelectAll();

        Assert.Equal(copied, layer.GetSelectedText());
    }

    [Fact]
    public void Line_endings_in_an_entry_are_replaced_in_the_whole_copy()
    {
        var layer = new DocumentSelectionLayer();
        layer.Register(new IndexEntry(MakeBlock("a\rb"), "a\rb", "\n"));
        layer.Register(new IndexEntry(MakeBlock("c"), "c", "\n"));
        layer.Register(new IndexEntry(MakeBlock("d"), "d", "\r\n"));
        layer.Register(new IndexEntry(MakeBlock("e"), "e", "\n"));

        layer.SelectAll();

        Assert.Equal("a\nb\nc\nd\ne", layer.GetSelectedText());
    }

    [Fact]
    public void Line_endings_in_the_copy_text_of_an_embedded_control_are_replaced()
    {
        var layer = new DocumentSelectionLayer();
        // "x\uFFFCy": the object replacement character stands for a control that copies as "1\r\n2".
        layer.Register(new IndexEntry(MakeBlock("x\uFFFCy"), "x\uFFFCy", "\n", new Dictionary<int, string> { [1] = "1\r\n2" }));

        layer.SelectAll();

        Assert.Equal("x1\n2y", layer.GetSelectedText());
    }

    private static TextBlock MakeBlock(string text) => new() { Text = text };

    // ── Pointer events ────────────────────────────────────────────────────────

    [Fact]
    public void OnPointerPressed_clears_existing_selection()
    {
        var layer = new DocumentSelectionLayer();
        layer.Register(new IndexEntry(MakeBlock("Hello"), "Hello", "\n"));
        layer.SetSelectionForTest(0, 5);

        // Point that won't hit (no visual tree) → HitTestOffset returns null
        layer.OnPointerPressed(new Point(999, 999));

        // Selection must be cleared; anchor is null → empty text
        Assert.Equal(string.Empty, layer.GetSelectedText());
    }

    [Fact]
    public void OnPointerMoved_with_no_anchor_does_nothing()
    {
        var layer = new DocumentSelectionLayer();
        layer.Register(new IndexEntry(MakeBlock("Hello"), "Hello", "\n"));

        // No anchor set → must not throw, selection stays empty, and no drag starts
        layer.OnPointerMoved(new Point(0, 0));

        Assert.Equal(string.Empty, layer.GetSelectedText());
        Assert.False(layer.IsSelecting);
    }

    [Fact]
    public void OnPointerMoved_with_anchor_but_no_layout_preserves_focus()
    {
        var layer = new DocumentSelectionLayer();
        layer.Register(new IndexEntry(MakeBlock("Hello"), "Hello", "\n"));
        layer.SetSelectionForTest(0, 3); // anchor=0, focus=3

        // HitTestOffset returns null (no visual tree) → focus unchanged
        layer.OnPointerMoved(new Point(999, 999));

        // Focus still at 3, so text is first 3 chars of "Hello"
        Assert.Equal("Hel", layer.GetSelectedText());
    }

    // ── Hit testing ───────────────────────────────────────────────────────────

    [Fact]
    public void HitTestOffset_returns_null_for_empty_layer()
    {
        var layer = new DocumentSelectionLayer();
        Assert.Null(layer.HitTestOffset(new Point(0, 0)));
    }

    [Fact]
    public void HitTestOffset_returns_null_when_entries_have_no_layout()
    {
        var layer = new DocumentSelectionLayer();
        layer.Register(new IndexEntry(MakeBlock("Hello"), "Hello", "\n"));
        layer.Register(new IndexEntry(MakeBlock("World"), "World", "\n"));

        // TextBlocks are not in a visual tree → TranslatePoint returns null
        Assert.Null(layer.HitTestOffset(new Point(10, 10)));
    }

    [Fact]
    public void HitTestEntry_returns_null_for_empty_layer()
    {
        var layer = new DocumentSelectionLayer();
        Assert.Null(layer.HitTestEntry(new Point(0, 0)));
    }

    [Fact]
    public void HitTestEntry_returns_null_when_entries_have_no_layout()
    {
        var layer = new DocumentSelectionLayer();
        layer.Register(new IndexEntry(MakeBlock("Hello"), "Hello", "\n"));

        // TextBlock not in visual tree → TranslatePoint returns null → no entry found
        Assert.Null(layer.HitTestEntry(new Point(10, 10)));
    }
}
