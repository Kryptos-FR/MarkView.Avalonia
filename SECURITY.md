# Security policy

## Reporting a vulnerability

Report it in a [bug report](https://github.com/Kryptos-FR/MarkView.Avalonia/issues/new?template=bug_report.yml), like any other bug, with the smallest document that shows it. The fix is released and listed in the release notes.

There is no bug bounty, and no guaranteed response time: MarkView.Avalonia is maintained on a best-effort basis and provided under the MIT license, "as is".

## Supported versions

Fixes go into the next release of the latest 12.x version, which is the upgrade path for earlier releases.

## What counts

The packages in this repository (`MarkView.Avalonia`, `MarkView.Avalonia.SyntaxHighlighting`, `MarkView.Avalonia.Svg`, `MarkView.Avalonia.Mermaid`, `MarkView.Avalonia.Math`) treat the Markdown they display as untrusted: a chat message, a language model's answer or a file from the web. A document that does any of the following is a vulnerability:

- ends the application, or blocks its UI thread or uses its memory far out of proportion to the document's size;
- reads a file, or sends a request, that the viewer's [`UrlTransform`](https://kryptos-fr.github.io/MarkView.Avalonia/guides/displaying-documents/#filtering-links-and-images) and [rules for images](https://kryptos-fr.github.io/MarkView.Avalonia/guides/images/) should have prevented;
- opens a link whose scheme is not in `MarkdownViewerDefaults.LaunchableLinkSchemes`, or runs code.

What an application chooses to allow (its own `UrlTransform`, `ResourceResolver`, link handlers, or a document loaded from a trusted place) is outside this scope.

A vulnerability in a dependency belongs to that project: [Avalonia](https://github.com/AvaloniaUI/Avalonia/security), [Markdig](https://github.com/xoofx/markdig), [SkiaSharp](https://github.com/mono/SkiaSharp), [Svg.Skia](https://github.com/wieslawsoltes/Svg.Skia), [Mermaider](https://github.com/nullean/mermaider), [CSharpMath](https://github.com/verybadcat/CSharpMath) or [TextMateSharp](https://github.com/danipen/TextMateSharp). Tell us too if MarkView exposes it to documents, so that we can work around it or update.
