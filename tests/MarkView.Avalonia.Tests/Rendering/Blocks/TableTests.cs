// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Markdig;
using Markdig.Extensions.Tables;
using MarkView.Avalonia.Rendering;
using Xunit;

namespace MarkView.Avalonia.Tests.Rendering.Blocks;

public class TableTests : RenderTestBase
{
    private static StackPanel RenderWithTables(string markdown)
    {
        var pipeline = new MarkdownPipelineBuilder().UsePipeTables().Build();
        return Render(markdown, pipeline);
    }

    private static StackPanel RenderWithTables(string markdown, PipeTableOptions options)
    {
        var pipeline = new MarkdownPipelineBuilder().UsePipeTables(options).Build();
        return Render(markdown, pipeline);
    }

    [AvaloniaFact]
    public void Pipe_table_renders_as_Grid()
    {
        var result = RenderWithTables("| A | B |\n|---|---|\n| 1 | 2 |");

        var grid = Assert.IsType<Grid>(Assert.Single(result.Children));
        Assert.Contains("markdown-table", grid.Classes);
    }

    [AvaloniaFact]
    public void Table_has_correct_column_count()
    {
        var result = RenderWithTables("| A | B | C |\n|---|---|---|\n| 1 | 2 | 3 |");

        var grid = Assert.IsType<Grid>(Assert.Single(result.Children));
        Assert.Equal(3, grid.ColumnDefinitions.Count);
    }

    [AvaloniaFact]
    public void Table_header_row_has_header_class()
    {
        var result = RenderWithTables("| H1 | H2 |\n|----|----|\n| a  | b  |");

        var grid = Assert.IsType<Grid>(Assert.Single(result.Children));
        // First row cells should have the header class
        var headerCell = grid.Children.OfType<Border>().First();
        Assert.Contains("markdown-table-header", headerCell.Classes);
    }

    [AvaloniaFact]
    public void Table_data_row_does_not_have_header_class()
    {
        var result = RenderWithTables("| H1 | H2 |\n|----|----|\n| a  | b  |");

        var grid = Assert.IsType<Grid>(Assert.Single(result.Children));
        // Data cells (row index 1) should not have header class
        var dataCells = grid.Children.OfType<Border>()
            .Where(b => Grid.GetRow(b) == 1);
        Assert.All(dataCells, cell => Assert.DoesNotContain("markdown-table-header", cell.Classes));
    }

    [AvaloniaFact]
    public void Table_without_header_renders()
    {
        // Some pipe table implementations allow headerless tables
        var result = RenderWithTables("| a | b |\n| c | d |");

        // Should still render something (exact behavior depends on Markdig parsing)
        Assert.NotEmpty(result.Children);
    }

    [AvaloniaFact]
    public void Column_alignment_maps_to_horizontal_alignment()
    {
        var result = RenderWithTables("| L | C | R |\n|:--|:-:|--:|\n| a | b | c |");

        var grid = Assert.IsType<Grid>(Assert.Single(result.Children));
        var dataCells = grid.Children.OfType<Border>().Where(b => Grid.GetRow(b) == 1).ToList();

        var leftPanel = Assert.IsType<StackPanel>(dataCells[0].Child);
        var centerPanel = Assert.IsType<StackPanel>(dataCells[1].Child);
        var rightPanel = Assert.IsType<StackPanel>(dataCells[2].Child);

        Assert.Equal(HorizontalAlignment.Left, leftPanel.HorizontalAlignment);
        Assert.Equal(HorizontalAlignment.Center, centerPanel.HorizontalAlignment);
        Assert.Equal(HorizontalAlignment.Right, rightPanel.HorizontalAlignment);
    }

    [AvaloniaFact]
    public void Column_without_alignment_marker_defaults_to_unset_horizontal_alignment()
    {
        var result = RenderWithTables("| A | B |\n|---|---|\n| 1 | 2 |");

        var grid = Assert.IsType<Grid>(Assert.Single(result.Children));
        var headerCell = grid.Children.OfType<Border>().First(b => Grid.GetRow(b) == 0);
        var panel = Assert.IsType<StackPanel>(headerCell.Child);

        Assert.Equal(HorizontalAlignment.Stretch, panel.HorizontalAlignment);
    }

    [AvaloniaFact]
    public void Inferred_column_widths_are_proportional_to_separator_dash_counts()
    {
        var options = new PipeTableOptions { InferColumnWidthsFromSeparator = true };
        var result = RenderWithTables("| A | B |\n|--|------|\n| 1 | 2 |", options);

        var grid = Assert.IsType<Grid>(Assert.Single(result.Children));
        Assert.Equal(2, grid.ColumnDefinitions.Count);

        var firstWidth = grid.ColumnDefinitions[0].Width;
        var secondWidth = grid.ColumnDefinitions[1].Width;

        Assert.Equal(GridUnitType.Star, firstWidth.GridUnitType);
        Assert.Equal(GridUnitType.Star, secondWidth.GridUnitType);
        Assert.True(secondWidth.Value > firstWidth.Value);
    }

    [AvaloniaFact]
    public void Without_width_inference_columns_are_equal_star_width()
    {
        var result = RenderWithTables("| A | B |\n|--|------|\n| 1 | 2 |");

        var grid = Assert.IsType<Grid>(Assert.Single(result.Children));
        Assert.All(grid.ColumnDefinitions, c => Assert.Equal(new GridLength(1, GridUnitType.Star), c.Width));
    }

    [AvaloniaFact]
    public void Cells_are_placed_in_row_major_grid_positions()
    {
        var grid = Assert.IsType<Grid>(Assert.Single(RenderWithTables("""
            | A | B |
            |---|---|
            | 1 | 2 |
            | 3 | 4 |
            """).Children));

        Assert.Equal(3, grid.RowDefinitions.Count);
        var positions = grid.Children.Cast<Border>().Select(b => (Grid.GetRow(b), Grid.GetColumn(b))).ToArray();
        Assert.Equal([(0, 0), (0, 1), (1, 0), (1, 1), (2, 0), (2, 1)], positions);
        Assert.All(grid.RowDefinitions, r => Assert.True(r.Height.IsAuto));
    }

    [AvaloniaFact]
    public void Grid_table_column_span_is_applied_and_shifts_following_cells()
    {
        const string markdown = """
            +-----+-----+-----+
            | a   | b   | c   |
            +=====+=====+=====+
            | wide      | d   |
            +-----+-----+-----+
            """;
        var grid = Assert.IsType<Grid>(Assert.Single(Render(markdown, new MarkdownPipelineBuilder().UseGridTables().Build()).Children));

        var bodyCells = grid.Children.Cast<Border>().Where(b => Grid.GetRow(b) == 1).ToArray();
        Assert.Equal(2, bodyCells.Length);
        Assert.Equal(2, Grid.GetColumnSpan(bodyCells[0]));
        Assert.Equal(2, Grid.GetColumn(bodyCells[1]));
        Assert.Equal(1, Grid.GetColumnSpan(bodyCells[1]));
    }

    [AvaloniaFact]
    public void Cells_carry_the_cell_class_and_header_cells_the_header_class()
    {
        var grid = Assert.IsType<Grid>(Assert.Single(RenderWithTables("""
            | A | B |
            |---|---|
            | 1 | 2 |
            """).Children));

        var cells = grid.Children.Cast<Border>().ToArray();
        Assert.All(cells, c => Assert.Contains("markdown-table-cell", c.Classes));
        Assert.All(cells.Where(c => Grid.GetRow(c) == 0), c => Assert.Contains("markdown-table-header", c.Classes));
        Assert.All(cells.Where(c => Grid.GetRow(c) == 1), c => Assert.DoesNotContain("markdown-table-header", c.Classes));
        Assert.All(cells, c => Assert.Equal(4, Assert.IsType<StackPanel>(c.Child).Spacing));
    }

    [AvaloniaFact]
    public void Grid_table_row_span_is_applied_to_the_spanning_cell()
    {
        const string markdown = """
            +---+---+---+
            | AAAAA | B |
            + AAAAA +---+
            | AAAAA | C |
            +---+---+---+
            | D | E | F |
            +---+---+---+
            """;
        var grid = Assert.IsType<Grid>(Assert.Single(Render(markdown, new MarkdownPipelineBuilder().UseGridTables().Build()).Children));

        var cells = grid.Children.Cast<Border>().ToArray();
        var spanning = Assert.Single(cells, c => Grid.GetRowSpan(c) == 2);
        Assert.Equal((0, 0), (Grid.GetRow(spanning), Grid.GetColumn(spanning)));
        Assert.Equal(2, Grid.GetColumnSpan(spanning));
        Assert.All(cells.Where(c => c != spanning), c => Assert.Equal(1, Grid.GetRowSpan(c)));
    }

    [AvaloniaFact]
    public void Row_with_more_cells_than_column_definitions_places_the_extra_cell_in_a_further_column()
    {
        var grid = Assert.IsType<Grid>(Assert.Single(RenderWithTables("""
            | A | B |
            |---|---|
            | 1 | 2 | 3 |
            """).Children));

        Assert.Equal(2, grid.ColumnDefinitions.Count);
        var bodyCells = grid.Children.Cast<Border>().Where(c => Grid.GetRow(c) == 1).ToArray();
        Assert.Equal([0, 1, 2], bodyCells.Select(Grid.GetColumn));
        Assert.Equal(["1", "2", "3"], bodyCells.Select(CellText));
    }

    [AvaloniaFact]
    public void Every_second_body_row_has_the_even_row_class()
    {
        var grid = Assert.IsType<Grid>(Assert.Single(RenderWithTables("""
            | A | B |
            |---|---|
            | 1 | 2 |
            | 3 | 4 |
            | 5 | 6 |
            | 7 | 8 |
            """).Children));

        var cells = grid.Children.Cast<Border>().ToArray();
        // Counted from the first row below the header, as CSS counts "tbody tr:nth-child(even)"
        Assert.Equal([2, 2, 4, 4], cells.Where(c => c.Classes.Contains("markdown-table-row-even")).Select(Grid.GetRow));
    }

    [AvaloniaFact]
    public void Header_rows_are_not_counted_as_body_rows()
    {
        const string markdown = """
            +---+
            | A |
            +===+
            | 1 |
            +---+
            | 2 |
            +---+
            """;
        var grid = Assert.IsType<Grid>(Assert.Single(Render(markdown, new MarkdownPipelineBuilder().UseGridTables().Build()).Children));

        var cells = grid.Children.Cast<Border>().ToArray();
        Assert.Equal([2], cells.Where(c => c.Classes.Contains("markdown-table-row-even")).Select(Grid.GetRow));
    }

    private static string CellText(Border cell) =>
        string.Concat(Assert.IsType<MarkdownSelectableTextBlock>(Assert.Single(Assert.IsType<StackPanel>(cell.Child).Children)).Inlines!.OfType<Run>().Select(r => r.Text));

    [AvaloniaFact]
    public void Every_second_body_row_is_marked_even()
    {
        var grid = Assert.IsType<Grid>(Assert.Single(RenderWithTables("| A |\n|---|\n| 1 |\n| 2 |\n| 3 |\n| 4 |").Children));

        var even = grid.Children.OfType<Border>()
            .Select(cell => cell.Classes.Contains("markdown-table-row-even"))
            .ToList();
        Assert.Equal([false, false, true, false, true], even);
    }
}
