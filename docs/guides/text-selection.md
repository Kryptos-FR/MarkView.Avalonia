---
title: "Selection and copy"
---

# Selection and copy

`MarkdownViewer` supports document-wide text selection via a transparent `DocumentSelectionLayer` overlay. The layer covers the entire rendered document and uses `TextBlock.TextLayout` hit-testing to map pointer positions to character offsets.

A mouse press beside the text, between two blocks or above or below everything starts the selection at the nearest text position, as in a browser (a touch there pans instead). A control that takes a press, such as a code block's copy button, starts none.

## User interactions

| Gesture / Key | Action |
|---------------|--------|
| Click + drag | Select a text range; near or past the top or bottom edge, the document [scrolls](#selecting-more-than-a-screen) |
| Double-click | Select the word under the pointer; dragging from there extends the selection a word at a time |
| Triple-click | Select the paragraph under the pointer (a line, in a code block); dragging from there extends the selection a paragraph at a time |
| `Ctrl+A` | Select all text in the document |
| `Ctrl+C` | Copy the current selection to the clipboard |
| Right-click or the menu key | Open the [context menu](#context-menu) |

A word is a run of letters, digits and underscores, with an apostrophe between two letters ("don't") or a dot or comma between two digits ("3.14", "1,000") inside it; a double-click on a space selects the spaces around it, and on punctuation that one character. The space after a word is not selected. Double-clicking a link opens it once, on the first click, and selects the word clicked.

## Selecting more than a screen

While a drag selects text, holding the pointer near the top or bottom edge of the viewer, or past it, scrolls the document and extends the selection to the text it brings into view, as a text box or a browser does. The further past the edge, the faster it scrolls; scrolling goes on while the pointer is held still and stops when the pointer moves back or the button is released. Scrolling with the mouse wheel during a drag extends the selection the same way.

The scrolling starts 24 pixels inside each edge (a quarter of the viewer's height in a short viewer), so it also works where the pointer cannot get past the edge, such as a viewer at the bottom of a window that fills the screen, or in the browser. A drag that starts within that band, on a line cut by the edge, only scrolls once the pointer has left the band or gone past the edge. Only the viewer's own scroll viewer scrolls: a viewer that does not scroll, such as one sized to its content inside a chat list, does not scroll its container.

## Programmatic API

```csharp
// Select all text
viewer.SelectAll();

// Clear the selection
viewer.ClearSelection();

// Read the current selection (lines separated by '\n')
string text = viewer.SelectedText;          // or viewer.GetSelectedText()

// Copy to clipboard (with the platform's line endings, "\r\n" on Windows), with HTML next to the text
await viewer.CopyToClipboardAsync();

// Read or copy the selection as Markdown
string markdown = viewer.GetSelectedMarkdown();
await viewer.CopyAsMarkdownAsync();
```

## Copying as Markdown

`GetSelectedMarkdown()` returns the selection as Markdown, and `CopyAsMarkdownAsync()` writes it to the clipboard as plain text. Lines are separated by `\n` in the first, by the platform's line endings in the second.

- A top-level block selected whole is copied as its own source text, with the source between consecutive whole blocks. Selecting the whole document (`Ctrl+A`) gives back the Markdown it was rendered from, as written, task toggles included.
- A block only partly selected, at either end of the selection, is rebuilt for its selected part: its text with its bold, italics, strikethrough, code, links and images, inside its heading, list item, task item, quote, alert, code fence or table row (a table keeps its header row). This part is written as normalised Markdown (`**bold**`, `*italic*`, `-` bullets, inline HTML for subscript, superscript, marked and inserted text), not with the source's own characters. Text that Markdown would read as syntax is escaped.
- A selection inside a single block copies only its text, with its inline syntax: a few words of a heading are not a heading, and part of a code block is its raw code.
- Formulas, diagrams and the controls of [fence renderers](custom-extensions.md#rendering-a-fence-language-as-your-own-control) are copied as their `MarkdownSelection.CopyText`, which is their source.
- Hidden content (a collapsed alert or details block) is left out of a partly selected block, as it is from the plain text.

A link written with a [reference](https://spec.commonmark.org/0.31.2/#link-reference-definitions) copied as part of a whole block keeps its `[text][ref]` form; the definition is only included when it is selected too.

## HTML on the clipboard

When the selection is copied (`Ctrl+C` or `CopyToClipboardAsync()`), the viewer also writes it as HTML, next to the plain text, so that pasting into a word processor, a chat or a web editor keeps headings, lists, emphasis, links, code and tables. The HTML is rendered by Markdig, with the viewer's pipeline, from what `GetSelectedMarkdown()` returns, so it holds exactly what was selected. Relative addresses are resolved against `BaseUri` (or the folder of `Source`).

Avalonia has no cross-platform HTML clipboard format, so the viewer writes `HTML Format` on Windows, `public.html` on macOS and `text/html` on Linux. In the browser and on mobile platforms, only the plain text is written.

Set `IsHtmlCopyEnabled="False"` to write the plain text alone. `CopyAsMarkdownAsync()` and a code block's copy button never write HTML.

## Context menu

The viewer has a context menu, opened by a right-click or, when the viewer or a link has the focus, by the menu key (the platform's `OpenContextMenu` hotkeys):

| Item | Action |
|------|--------|
| Copy | Copies the selection, as `Ctrl+C` does. Disabled when nothing is selected. |
| Copy as Markdown | Copies the selection [as Markdown](#copying-as-markdown). Disabled when nothing is selected. |
| Copy link | Copies the address of the link the menu was opened on, as written in the document. Shown only on a link, under the pointer or focused with `Tab`. |
| Copy link to heading | Copies a [link to the heading](#copying-a-link-to-a-heading) the menu was opened on. Shown only on a heading, under the pointer. |
| Copy table | Copies the whole table the menu was opened on, whatever is selected, as [tab-separated values](#copying-a-table) and an HTML table. Shown only on a table, under the pointer or holding the focused link. |
| Copy table as Markdown | Copies that table as [Markdown](#copying-a-table). Shown with Copy table. |
| Save image as… | Saves the image or Mermaid diagram the menu was opened on to a file, see [Saving images and diagrams](images.md#saving-images-and-diagrams). Shown only on one, under the pointer or focused with `Tab`, while `IsImageSaveEnabled` is set. |
| Select all | Selects the whole document, as `Ctrl+A` does. |

A right-click on text outside the selection clears it first, as in a text editor; a right-click inside it keeps it, so it can be copied.

The menu is the viewer's default `ContextFlyout`, used only when the application sets neither `ContextFlyout` nor `ContextMenu`. Set either one, locally or in a style, to show your own menu, or set `ContextFlyout` to `null` to have none:

```xml
<mv:MarkdownViewer ContextFlyout="{x:Null}" />
```

The labels are resources, read each time the menu opens, so they can be translated or reworded like any other resource:

| Resource key | Default |
|--------------|---------|
| `StringTextFlyoutCopyText` | `Copy` (the key a `TextBox`'s own menu uses, so a translation of it applies to both) |
| `MarkdownStringCopyAsMarkdown` | `Copy as Markdown` |
| `MarkdownStringCopyLink` | `Copy link` |
| `MarkdownStringCopyHeadingLink` | `Copy link to heading` |
| `MarkdownStringCopyTable` | `Copy table` |
| `MarkdownStringCopyTableAsMarkdown` | `Copy table as Markdown` |
| `MarkdownStringSaveImage` | `Save image as…` |
| `MarkdownStringSelectAll` | `Select all` |

```xml
<Application.Resources>
  <x:String x:Key="StringTextFlyoutCopyText">Copier</x:String>
  <x:String x:Key="MarkdownStringCopyAsMarkdown">Copier en Markdown</x:String>
  <x:String x:Key="MarkdownStringCopyLink">Copier le lien</x:String>
  <x:String x:Key="MarkdownStringCopyHeadingLink">Copier le lien vers le titre</x:String>
  <x:String x:Key="MarkdownStringCopyTable">Copier le tableau</x:String>
  <x:String x:Key="MarkdownStringCopyTableAsMarkdown">Copier le tableau en Markdown</x:String>
  <x:String x:Key="MarkdownStringSaveImage">Enregistrer l'image sous…</x:String>
  <x:String x:Key="MarkdownStringSelectAll">Tout sélectionner</x:String>
</Application.Resources>
```

Each item has a style class (`markdown-context-copy`, `markdown-context-copy-markdown`, `markdown-context-copy-link`, `markdown-context-copy-heading-link`, `markdown-context-copy-table`, `markdown-context-copy-table-markdown`, `markdown-context-save-image`, `markdown-context-select-all`), for instance to give it an icon or hide it:

```xml
<Style Selector="MenuItem.markdown-context-copy-markdown">
  <Setter Property="IsVisible" Value="False" />
</Style>
```

### Copying a link to a heading

Copy link to heading writes the address of the document with the heading's [anchor](displaying-documents.md#anchors) as its fragment, such as `https://example.com/guide.md#installation`, when the document was loaded through `Source` from the web or a file: the link opens the document at that heading in a viewer given it as its `Source`, and on a site that makes the same GitHub-style anchors. Any fragment `Source` had is replaced, and its query is kept. A document set through `Markdown`, or loaded from the application's resources (`avares://`), gives the anchor alone, such as `#installation`, which links to the heading from the same document.

### Copying a table

Copy table writes the table as tab-separated values, one line per row, which a spreadsheet such as Excel, LibreOffice Calc or Google Sheets pastes as cells. Each cell's text is the one selecting it would copy (an image gives its alt text); a tab or line break in a cell becomes a space, and a cell spanning several columns is followed by empty ones. While `IsHtmlCopyEnabled` is on, an HTML `<table>` is written next to it, with the cells' emphasis, code and links, for word processors and web editors (see [HTML on the clipboard](#html-on-the-clipboard)).

Copy table as Markdown writes the table's source text when it is a top-level block of the document, exactly as written. A table inside a list, a quote or an alert is rebuilt from its cells as a normalised Markdown table, without the list or quote around it.

Both copy the whole table, whatever is selected, and leave the selection as it is.

## Selection changes

`SelectionChanged` is raised whenever the selected range changes: at each step of a drag that moves its end to another character, on `SelectAll()` and `ClearSelection()`, on a click that clears it, when a new document replaces the one it was in, and when a [streaming](streaming.md) update shortens or clears it. It is not raised when the range stays the same, so pressing `Ctrl+A` twice raises it once.

When a drag that changed the selection ends, `SelectionChanged` is raised once more. `e.IsSelecting` (`MarkdownSelectionChangedEventArgs`) is `true` for the events raised during the drag and `false` for that last one and every other change, so a handler that only needs the final selection skips the rest:

```csharp
viewer.SelectionChanged += (_, e) =>
{
    if (!e.IsSelecting) preview.Text = viewer.SelectedText;
};
```

`HasSelection` is a bindable read-only property, `true` while some text is selected. It only changes when the selection starts or stops being empty, so it suits a Copy button's `IsEnabled`:

```xml
<Button Content="Copy" IsEnabled="{Binding #Viewer.HasSelection}" Click="OnCopy" />
```

```csharp
viewer.SelectionChanged += (_, _) => status.Text = $"{viewer.SelectedText.Length} characters selected";
```

The event args carry no text, so raising the event allocates no string. `SelectedText` is built on the first read after the selection changes, and later reads return the same string until it changes again (or an alert in it is folded or unfolded). It is not a bindable property.

`SelectionChanged` is a bubbling routed event (`MarkdownViewer.SelectionChangedEvent`), so a container holding several viewers, such as a chat list, can handle it once for all of them; `e.Source` is the viewer.

## Changing what is copied

`CopyingToClipboard` is raised before the viewer writes anything to the clipboard, when the selection is copied (`Ctrl+C`, `CopyToClipboardAsync()` or `CopyAsMarkdownAsync()`), when the [copy button](code-blocks.md#toolbar-and-copy-button) of a code block or a [display formula](math.md#copy-button) is clicked, and when the [context menu](#context-menu) copies a link or a table. It is not raised when there is nothing to copy.

| Property | Meaning |
|----------|---------|
| `Origin` | What is copied: `MarkdownCopyOrigin.Selection`, `MarkdownCopyOrigin.SelectionAsMarkdown`, `MarkdownCopyOrigin.CodeBlock`, `MarkdownCopyOrigin.MathBlock` (a display formula's TeX source), `MarkdownCopyOrigin.Link`, `MarkdownCopyOrigin.HeadingLink`, `MarkdownCopyOrigin.Table` (tab-separated values) or `MarkdownCopyOrigin.TableAsMarkdown` |
| `Text` | The text to write, lines separated by `\n`. Set it to change what is written; it is written with the platform's line endings. Set to `null` or `""`, nothing is written. |
| `Html` | The [HTML](#html-on-the-clipboard) written next to the text, for `Selection` and `Table` only; `null` otherwise, and when `IsHtmlCopyEnabled` is off or the platform has no HTML format. Set it to change or drop the HTML. |
| `Cancel` | Set to `true` to write nothing, for instance when the application writes the clipboard itself. A copy button then shows no confirmation. |

```csharp
viewer.CopyingToClipboard += (_, e) =>
{
    if (e.Origin == MarkdownCopyOrigin.Selection)
        e.Text += "\n\nCopied from the docs";
};
```

Like `SelectionChanged`, it is a bubbling routed event (`MarkdownViewer.CopyingToClipboardEvent`).

## What is selectable

All text-bearing block types are registered with the selection layer:

- Paragraphs
- Headings
- Code blocks (the code only: never their toolbar or [line numbers](code-blocks.md#line-numbers-wrapping-and-height))
- Blockquotes
- List items, including their markers (`•`, `1.`, or the `☑`/`☐` task-list glyph — for a clickable task-list checkbox, its current state) and any code blocks or tables nested inside them
- Table cells (tab-separated when copying)
- Footnote definitions
- The paragraphs and headings of [HTML blocks](markdown.md#html-subset), and the blocks of an aligned `<div>`

Non-text content is copied as a text equivalent:

| Content | Highlighted | Copied as |
|---------|-------------|-----------|
| Image (including linked images, HTML `<img>` and YouTube thumbnails) | With the surrounding text | Its alt text; nothing when it has none |
| HTML `<kbd>` key ([HTML subset](markdown.md#html-subset)) | As a whole, with the surrounding text | Its text |
| Inline math (`MarkView.Avalonia.Math`) | With the surrounding text | Its source between its own delimiters: `$...$`, `\(...\)`, or `\[...\]` within a line |
| Display math (`MarkView.Avalonia.Math`) | As a whole block | Its source between `$$` lines, or `\[` and `\]` lines |
| Mermaid diagram (`MarkView.Avalonia.Mermaid`) | As a whole block | Its source in a ```` ```mermaid ```` fence |
| Control of a [fence renderer](custom-extensions.md#rendering-a-fence-language-as-your-own-control) | As a whole block | Its source in its fence, or the control's own `MarkdownSelection.CopyText` |

Hidden content is not selectable: the body of a collapsed [foldable alert](markdown.md#alerts) (`> [!NOTE]-`) [details block](markdown.md#details-blocks) (`<details>`) or [heading section](folding.md#foldable-headings) is skipped by hit-testing, highlighting and copy (`Ctrl+A` then `Ctrl+C` copies the text around it) until it is expanded. The same applies to any block a custom renderer hides with `IsVisible`. An alert's header and a details block's summary are not selectable; clicking one toggles its block instead of starting a selection.

Content scrolled out of view inside the document is treated the same way while it is out of view: the lines of a code block taller than [`CodeBlockMaxHeight`](code-blocks.md#line-numbers-wrapping-and-height) that lie above or below its scroll viewport are neither hit-tested nor highlighted, so pointing at the text right below such a block selects that text, not the block's hidden lines. They are still copied when the selection spans them.

Custom renderers opt their own non-text controls in through the `MarkdownSelection.CopyText` attached property — see [Content that is not text](custom-extensions.md#content-that-is-not-text).

[Finding text](find-in-document.md) searches the same text blocks and draws its matches on the same overlay, under the selection; the two are independent, so finding never changes the selection and selecting never clears the matches.

## How it works

`DocumentSelectionLayer` is a single transparent `Control` rendered in a single-cell `Grid` on top of the document. It tracks a start and end character offset across the entire flattened character index built by the renderer.

On `PointerMoved`, the layer calls `TextBlock.TextLayout.HitTestPoint` + `TranslatePoint` for each registered text block to find the nearest character offset, then redraws the selection highlight rectangles using `HitTestTextRange`. While the pointer is above or below the viewport, it hits the text at the viewport's edge instead. The viewer scrolls on the rendered frames (`TopLevel.RequestAnimationFrame`), and after each layout pass that finds the scroll offset moved during a drag, it hit-tests the pointer again, so content realized on the way by [lazy rendering](displaying-documents.md#lazy-rendering) is laid out before it is selected. Both are limited to the part of each text block that its clipping ancestors inside the document (such as a code block's `ScrollViewer`) leave visible.

On copy, `GetSelectedText()` extracts the substring from each text block's registered text and joins them with newlines (tabs between table cells, a space after a list marker). Every line ending in the result is `\n`, including those inside code blocks and copy texts. The clipboard, both from `Ctrl+C` and from a code block's copy button, gets the platform's line endings instead (`Environment.NewLine`, so `\r\n` on Windows). A list item's marker is registered as its own text block, so it is highlighted with the item and selection offsets inside the item text line up with what is rendered.

A control embedded in a text block (`InlineUIContainer`) occupies one character position in its `TextLayout`, so it is registered as a U+FFFC placeholder that keeps selection offsets aligned with the layout. A block control with copy text is registered as an entry of its own, one placeholder long, whose bounds are hit-tested and highlighted as a whole. On copy, each placeholder is replaced by the control's `MarkdownSelection.CopyText`.
