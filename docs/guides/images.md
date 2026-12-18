---
title: "Images and diagrams"
---

# Images and diagrams

Images load in the background and scale down to the viewer's width. Clicking one can open it in a lightbox, and the SVG and Mermaid packages add vector images and diagrams:

```xml
<mv:MarkdownViewer IsImageZoomEnabled="True" ImageResizeMode="ScaleDownToFit" />
```

```csharp
viewer.UseSvg();       // MarkView.Avalonia.Svg
viewer.UseMermaid();   // MarkView.Avalonia.Mermaid
```

```markdown
![Screenshot](images/screenshot.png =640x480)
```

Relative addresses resolve against `BaseUri` or the folder of `Source` (see [Displaying documents](displaying-documents.md#relative-links-and-images)). Bitmaps (PNG, JPEG, GIF, BMP, WebP…) load from `http` and `https` addresses, local files (`file://`), embedded resources (`avares://`), `data:image/…` addresses and whatever a [resource resolver](displaying-documents.md#reading-from-your-own-storage) opens; a remote response over 64 MB is not loaded, nor is a bitmap whose header claims more than `MarkdownViewerDefaults.MaxImagePixels` pixels (64 megapixels by default, such as 8192 by 8192: decoded, a pixel takes 4 bytes, and a small file of a single colour can claim far more). A `file://` image loads only from the document's own machine: never in a document from `http(s)://` (its `BaseUri` or `Source`), and one on a network share (`file://server/share/…`, or `//server/share/…` and `\\server\share\…` in a document without a base address, which .NET reads as the same) only in a document from that same server, since reading a share signs in to it with the user's credentials on Windows. Any other shows its [placeholder](#images-that-fail-to-load). With [lazy rendering](displaying-documents.md#lazy-rendering), an image starts loading when it is about to scroll into view.

## Sizing

`ImageResizeMode` sets how an image without a size hint scales to the viewer's width:

| Mode | Behaviour |
|------|----------|
| `ScaleDownToFit` (default) | Scales down to fit the width; never enlarged past its natural size. |
| `Natural` | Its natural pixel size. A wider image is cut off, since the viewer does not scroll horizontally by default. |
| `Fill` | Always fills the width, enlarging small images. |

```xml
<Style Selector="mv|MarkdownViewer">
  <Setter Property="ImageResizeMode" Value="Fill" />
</Style>
```

`![alt](url =WxH)` caps one image at `W`×`H` pixels, whatever the mode: a larger image is scaled down to fit, a smaller one is never enlarged. The `width` and `height` attributes of an HTML `<img>` act the same way, and either can be given alone. In code (code spans and code blocks), a hint is text and shows as written.

`Fill` and `ScaleDownToFit` need a width to scale to, which the template's `ScrollViewer` gives while its horizontal scroll bar is disabled (the default). With `ScrollViewer.HorizontalScrollBarVisibility="Auto"` on the viewer, or a template without `PART_ScrollViewer`, they may behave like `Natural`.

## Images for light and dark themes

An image whose address ends with `#gh-dark-mode-only` shows only in a dark theme, and one whose address ends with `#gh-light-mode-only` only in a light theme, as on GitHub. Put one of each side by side for an image that follows the theme:

```markdown
![Build times](media/chart.light.png#gh-light-mode-only)
![Build times](media/chart.dark.png#gh-dark-mode-only)
```

- Two marked images next to each other, one for each theme, show as one image: its address switches when the theme changes, and it keeps the alt text and size of the first one. They can be separated by spaces or a line break, but nothing else, and can each be the only content of a link to the same address (`[![…](…#gh-light-mode-only)](url) [![…](…#gh-dark-mode-only)](url)`). It is selected, copied, saved and reached with Tab as one image.
- A marked image on its own shows nothing in the other theme: it is not loaded, takes no room and is hidden from screen readers, but is still copied with a selection, and a link around it is still reached with Tab.
- The mark is not part of the address the [image loaders](custom-extensions.md#writing-a-custom-image-loader) get. It works for an HTML `<img>` too; the HTML way of doing this, `<picture>` with `prefers-color-scheme` sources, is in the [HTML subset](markdown.md#html-subset).
- The theme is the application's (`Application.ActualThemeVariant`); a viewer on a hidden tab catches up when it is shown.
- With a [`UrlTransform`](displaying-documents.md#filtering-links-and-images), the address for each theme goes through it as an image when that theme is shown, `<picture>` sources included; one it drops shows the [placeholder](#images-that-fail-to-load) in that theme only.

## Images that fail to load

When an image cannot be loaded (no loader accepts its address, the server answers with an error, the data cannot be decoded…), a small placeholder shows in its place: a broken-image icon followed by the alt text, in a muted colour. Selection still copies the alt text. The placeholder is one line high whatever the `=WxH` hint, which only caps it, so a missing picture never leaves a large empty box in the text. Removing an image while it loads (a new render, a closed document) cancels the load.

## Animated images

An animated GIF or WebP plays, looping as many times as its file says. Setting `IsImageAnimationEnabled` to `false` pauses every animation of the viewer on the frame it shows, and setting it back resumes them, without rendering the document again. Bind it to the window's `IsActive` so that animations pause while the application is in the background, or to the application's own reduced-motion setting:

```xml
<mv:MarkdownViewer IsImageAnimationEnabled="{Binding $parent[Window].IsActive}" />
```

- WCAG asks that users can pause an animation: see [Accessibility](accessibility.md#animated-images).
- An animation also pauses on its own while it is scrolled out of view or hidden (an inactive tab, a collapsed panel). An image that leaves the document (a new render, a block taken out by [virtualization](long-documents.md)) releases its decoded frames, and plays from its first frame if it comes back.
- Each image that shows an animation plays it on its own, from the same cached file. Frames are decoded one at a time on the thread pool, by SkiaSharp, with which Avalonia draws: only one decoded frame is kept, however many frames the file has. A frame of 800 by 500 pixels takes about 2 ms to decode.
- A frame that asks to be shown for 10 ms or less is shown for 100 ms, as in browsers.
- The lightbox plays the animation too, and saving the image saves the frame it shows, as PNG.

## Lightbox

With `IsImageZoomEnabled` (off by default), clicking an image opens it in a lightbox over the viewer, as large as fits but never enlarged past its natural size. Mermaid diagrams and the display formulas of the Math package (see [Math](math.md#lightbox)), drawn as vectors, are enlarged up to twice their size to fit.

- The mouse wheel, a pinch, or the + and − keys zoom, about the pointer, the pinch or the centre; the toolbar at the bottom has zoom out, zoom in and fit buttons and shows the zoom level. The 0 key fits the picture again.
- Dragging or the arrow keys pan a picture larger than the lightbox. The zoom goes from the fitted size to eight times the natural size.
- Clicking outside the picture and the toolbar, the close button, or Escape closes it.
- Zoomable pictures show a zoom-in cursor and are focusable: Enter or Space opens the lightbox, which keeps the focus until it closes, then returns it.
- An image inside a link opens the link instead, and ending a selection drag on an image does not open it.
- The lightbox covers the viewer, not the window, and is part of it, so it works with any template and on every platform. Rendering another document closes it.

## Saving images and diagrams

An image or a diagram can be saved to a file: with the save button of the lightbox, `Ctrl+S` (`Cmd+S` on macOS) in the lightbox, or **Save image as…** in the viewer's [context menu](text-selection.md#context-menu), which works with the lightbox off too. The platform's save picker asks where; in a browser without one (Firefox, Safari), the file is downloaded.

| Picture | Formats | Suggested name |
|---------|---------|----------------|
| Mermaid diagram | SVG or PNG, in the colours it is shown in, on its background | `diagram` |
| SVG image (Svg package) | SVG (the image's own file) or PNG | The last segment of its address |
| Any other image | PNG, with the image's own pixels | The last segment of its address |

A picture drawn as vectors is written as PNG at twice its size (at most 8192 pixels along its longer side). A video thumbnail and an image that failed to load cannot be saved.

Saving raises `SavingImage` first. A handler can change the suggested name, or set `Cancel` and write the picture itself:

```csharp
viewer.SavingImage += async (_, e) =>
{
    e.Cancel = true;
    var format = e.Formats[0];
    await using var file = File.Create(Path.Combine(exportFolder, $"{e.SuggestedFileName}.{format.ToString().ToLowerInvariant()}"));
    await e.WriteAsync(format, file);
};
```

`IsImageSaveEnabled="False"` hides the save button and the menu item.

## Image cache

Loaded images are kept in a memory cache shared by every viewer, so showing an image again (the document rendered again, a viewer recreated when its tab is shown, the same image twice) neither downloads nor decodes it again:

```csharp
MarkdownViewerDefaults.ImageCacheSize = 200L * 1024 * 1024; // bytes; 0 turns the cache off. Default: 100 MB
MarkdownViewerDefaults.ClearImageCache();                    // after the images behind some addresses changed
```

- An image is cached under its resolved address, the types of the [image loaders](custom-extensions.md#writing-a-custom-image-loader) in use and the [resource resolver](displaying-documents.md#reading-from-your-own-storage) they read through. The cache keeps that resolver alive as long as it holds images read through it. A custom loader whose result depends on more than the address (settings passed to its constructor, for instance) should use addresses that tell those results apart, or clear the cache when the settings change.
- A bitmap weighs 4 bytes per pixel (a 1920×1080 photo is about 8 MB); any other image, such as an SVG drawing, as much as a bitmap of its size.
- Past `ImageCacheSize`, the least recently used images are evicted first. They are never disposed, since a viewer may still show them. Lowering the size evicts the images beyond it at once.
- An image heavier than a tenth of the size (10 MB by default) is shown but not cached, so one large picture never pushes the others out.
- A failed load is never cached. Loads of the same image at the same time share one download, cancelled only when every viewer waiting for it has dropped the image.
- `ClearImageCache()` keeps the images already shown; only the next render loads them again. The cache is thread-safe.

## SVG images

The `MarkView.Avalonia.Svg` package renders SVG images with [Svg.Skia](https://github.com/wieslawsoltes/Svg.Skia), the vector library Avalonia uses itself:

```csharp
viewer.UseSvg();
MarkdownViewerDefaults.Extensions.AddSvg();   // every viewer
```

| Address | Handled as |
|----------|-----------|
| `https://example.com/icon.svg` | Downloaded and read as SVG |
| `avares://MyApp/Assets/logo.svg` | Read from the application's embedded resources as SVG |
| Any other `http` or `https` address | Tried as SVG; when the response is not SVG, the bitmap loader takes it, so badge services such as shields.io, which serve SVG without a `.svg` address, work |
| `data:image/svg+xml;base64,…`, `data:image/svg+xml,…` | Decoded and read as SVG |
| `data:image/png;base64,…` and other images | Left to the bitmap loader |

A relative address is resolved against `BaseUri` first.

An SVG in a document draws the images it references from other files (`<image href="…">`) when the document may load them: each address is resolved against the SVG's own address, then goes through [`UrlTransform`](displaying-documents.md#filtering-links-and-images) as an image, the rules for `file://` images above and the resource resolver, like an image of the document. A relative address in a `data:` SVG leads nowhere. At most 32 images are read for one SVG, those of the SVG images it draws included (four levels deep), each up to 64 MB.

Anything else an SVG references outside itself, such as a `<use>` that points to another file, or a `url(…)` in a clip path, mask, filter or marker, is not loaded, since Svg.Skia would load it by itself, past those rules. References inside the SVG (`#id`) and `data:` images still work. Saving the image keeps the file as it was.

## Mermaid diagrams

The `MarkView.Avalonia.Mermaid` package draws fenced `mermaid` blocks as diagrams, with [Mermaider](https://github.com/nullean/mermaider), in .NET: no browser, WebView or JavaScript.

```csharp
viewer.UseMermaid();
MarkdownViewerDefaults.Extensions.AddMermaid();   // every viewer
```

````markdown
```mermaid
flowchart LR
    A[Input] --> B[MarkdownViewer]
    B --> C[Avalonia UI]
```
````

It draws the diagram types Mermaider supports: flowcharts, sequence, class, state and entity-relationship diagrams, Gantt and pie charts, git graphs, mind maps, timelines and more. A diagram that fails to render shows its source as text.

Diagrams are painted in one of three styles, `MermaidStyle.Quiet` by default:

```csharp
viewer.UseMermaid(MermaidStyle.Blueprint);
```

| Style | Look |
|---|---|
| `Quiet` | Tinted boxes with a soft gradient and a light shadow, the accent marking what to look at |
| `Blueprint` | A technical drawing: outlines first, square corners, monospace captions, accent heads and rules |
| `Tonal` | Filled tonal blocks without outlines, with generous corner radii and a soft shadow |

- **Colours** come from `MermaidTheme.axaml` (see [Choosing packages](../packages.md#theme-files)); a diagram is drawn again in the new colours when the theme variant changes, in place, so the scroll position is kept.
- **Fonts**: labels use the document's font (the viewer's `FontFamily`, also when viewers use different ones or it changes), so fonts embedded in the application, such as Inter, work on every platform, including the browser, where SkiaSharp has no fonts of its own.
- **When it renders**: on the desktop, diagrams render in the background as soon as the viewer is shown; in the browser, when they are about to scroll into view.
- **Cache**: the last 16 diagrams drawn, by any viewer, are kept with their source, colours, style and font, so rendering the same diagram again (the document re-rendered after an option change, a streamed answer, a new viewer) shows it at once. Diagrams that render at the same time share one render.
- **Streaming**: a `mermaid` fence at the end of streamed text shows as code until a blank line or another block follows it.
- Other fenced blocks are still code blocks, highlighted when the SyntaxHighlighting package is registered too, in either order.

## YouTube thumbnails

With `UseMediaLinks()`, an image whose address is a YouTube video (`![title](https://youtu.be/…)`) shows the video's thumbnail with a play button, and clicking it opens the video like a link (through `LinkClicked`).

## Styling images

An image is an `Image.markdown-image`; a failed one a `Border.markdown-image-failed`. The lightbox is a `Panel.markdown-image-lightbox` (select it with `:is(Panel)`, since it is a subclass) holding the `Image.markdown-image-lightbox-image`, the `Button.markdown-image-lightbox-close` and the `Border.markdown-image-lightbox-toolbar` with its buttons; the [style class reference](../reference/style-classes.md#core) lists them all. The buttons' tooltips and accessible names come from the theme, so they can be translated:

```xml
<Style Selector="Button.markdown-image-lightbox-close">
  <Setter Property="ToolTip.Tip" Value="Fermer" />
  <Setter Property="AutomationProperties.Name" Value="Fermer" />
</Style>
<!-- A lighter backdrop, with more room around the image -->
<Style Selector=":is(Panel).markdown-image-lightbox">
  <Setter Property="Background" Value="#99000000" />
</Style>
<Style Selector="Image.markdown-image-lightbox-image">
  <Setter Property="Margin" Value="96" />
</Style>
```

The colours of the placeholder and the lightbox are [resource keys](../reference/resource-keys.md#images).
