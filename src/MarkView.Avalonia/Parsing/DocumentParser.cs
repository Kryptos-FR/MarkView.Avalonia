// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia.Logging;

using Markdig;
using Markdig.Helpers;
using Markdig.Syntax;

namespace MarkView.Avalonia.Parsing;

/// <summary>
/// Parses the text the viewer shows. Text Markdig cannot parse, such as text nested deeper than the pipeline's
/// <see cref="MarkdownPipeline.MaximumNestingDepth"/> (128 by default: <c>&gt;</c> written 128 times is enough),
/// becomes a single code block that shows the text as it is, rather than an exception: the text can come from
/// anywhere, and an exception thrown from a property setter or a streaming update would end the application.
/// </summary>
internal static class DocumentParser
{
    /// <summary>
    /// The document <paramref name="text"/> parses to with <paramref name="pipeline"/>, or, when the parser throws,
    /// a document of one code block holding the text.
    /// </summary>
    public static MarkdownDocument Parse(string text, MarkdownPipeline pipeline)
    {
        try
        {
            return Markdown.Parse(text, pipeline);
        }
        catch (Exception e)
        {
            // Stryker disable once all : the message text is diagnostic output only
            Logger.TryGet(LogEventLevel.Warning, LogArea.Control)?.Log(null,
                "The Markdown could not be parsed, so it is shown as text: {Exception}", e);
            return AsCodeBlock(text);
        }
    }

    /// <summary>A document of one code block whose lines are those of <paramref name="text"/>, at their source positions.</summary>
    internal static MarkdownDocument AsCodeBlock(string text)
    {
        var block = new CodeBlock(null!) { Line = 0, Column = 0 };
        var start = 0;
        var line = 0;
        while (true)
        {
            var end = text.IndexOfAny(['\r', '\n'], start);
            var slice = new StringSlice(text, start, (end < 0 ? text.Length : end) - 1);
            block.AppendLine(ref slice, 0, line, start, false);
            if (end < 0)
                break;
            start = end + (text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n' ? 2 : 1);
            // A line break that ends the text starts no line.
            if (start == text.Length)
                break;
            line++;
        }
        block.Span = new SourceSpan(0, text.Length - 1);

        var document = new MarkdownDocument { Span = block.Span };
        document.Add(block);
        return document;
    }
}
