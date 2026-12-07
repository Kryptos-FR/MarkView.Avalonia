// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;

using Avalonia.Media;
using Avalonia.Media.Immutable;
using MarkView.Avalonia.Extensions;
using TextMateSharp.Grammars;
using TextMateSharp.Themes;

namespace MarkView.Avalonia.SyntaxHighlighting;

/// <summary>
/// Tokenises source-code lines using TextMate grammars and maps token
/// scopes to <see cref="IBrush"/> colours via the chosen theme.
/// </summary>
public sealed class TextMateHighlighter : ICodeHighlighter
{
    private readonly TextMateGrammars _grammars;
    private readonly Theme _theme;

    // Brush cache: theme colour hex string → brush (avoids per-token allocation)
    private readonly Dictionary<string, IBrush> _brushCache = new(StringComparer.OrdinalIgnoreCase);

    // Tokens of recent lines; read-only, since the same list is returned for the same line.
    private readonly LineTokenCache<ReadOnlyCollection<(string Text, IBrush? Foreground)>> _tokenCache = new();

    public TextMateHighlighter(ThemeName theme = ThemeName.DarkPlus)
        : this(new TextMateGrammars(theme), theme)
    {
    }

    internal TextMateHighlighter(TextMateGrammars grammars, ThemeName theme)
    {
        _grammars = grammars;
        _theme = Theme.CreateFromRawTheme(grammars.Options.LoadTheme(theme), grammars.Options);
    }

    /// <inheritdoc/>
    /// <remarks>The line is highlighted on its own, as the first line of a block.</remarks>
    public IReadOnlyList<(string Text, IBrush? Foreground)>? Highlight(ReadOnlyMemory<char> line, string? language)
    {
        object? state = null;
        return Highlight(line, language, ref state);
    }

    /// <inheritdoc/>
    public IReadOnlyList<(string Text, IBrush? Foreground)>? Highlight(ReadOnlyMemory<char> line, string? language, ref object? state)
    {
        if (string.IsNullOrEmpty(language))
            return null;

        var grammar = _grammars.Get(language);
        if (grammar == null)
            return null;

        var start = state as IStateStack;
        if (_tokenCache.TryGet(grammar, start, line.Span, out var cached, out var end))
        {
            state = end;
            return cached;
        }

        var tokens = new List<(string Text, IBrush? Foreground)>();
        end = Tokenize(grammar, line, start, (text, scopes) => tokens.Add((text, GetBrush(scopes))));
        var result = tokens.AsReadOnly();
        _tokenCache.Add(grammar, start, line.Span, result, end);
        state = end;
        return result;
    }

    /// <summary>
    /// The longest line that is tokenised. Most lines take time in proportion to their length, but a deeply nested
    /// one, such as minified JSON, takes more, on the UI thread, so a longer line is shown in the block's plain
    /// colour, as editors do with long lines.
    /// </summary>
    internal const int MaxTokenizedLineLength = 500;

    /// <summary>
    /// The longest a line is tokenised for; a line that takes longer is shown in the block's plain colour. It only stops a
    /// grammar stuck on a line. The time also covers compiling the grammar's expressions, which happens the first time a
    /// line needs them and can take hundreds of milliseconds for a large grammar on a slow machine, so a stopped line is
    /// tokenised once more while its grammar has <see cref="CompileRetries"/> left.
    /// </summary>
    internal static readonly TimeSpan LineTimeLimit = TimeSpan.FromSeconds(1);

    /// <summary>
    /// How many stopped lines a grammar tokenises again: the second time, the expressions the first one compiled are
    /// ready. A grammar that is slow on its own text costs at most this many extra time limits.
    /// </summary>
    internal const int CompileRetries = 3;

    // Retries each grammar has used; weak, so a grammar of a released highlighter can be collected.
    private static readonly ConditionalWeakTable<IGrammar, StrongBox<int>> RetriesUsed = new();

    /// <summary>
    /// Splits <paramref name="line"/>, which starts in state <paramref name="start"/> (<c>null</c> for a first line),
    /// into its tokens' text and scopes, and returns the state it ends in. Scopes do not depend on the colour theme;
    /// <see cref="GetBrush"/> maps them to a colour. A line longer than <see cref="MaxTokenizedLineLength"/>, or that
    /// takes longer than <paramref name="timeLimit"/> (<see cref="LineTimeLimit"/> by default) even when tokenised
    /// again, is one token without scopes, and the next line starts in the state this one started in.
    /// </summary>
    internal static IStateStack Tokenize(IGrammar grammar, ReadOnlyMemory<char> line, IStateStack? start, Action<string, IList<string>> token,
        TimeSpan? timeLimit = null)
    {
        if (line.Length > MaxTokenizedLineLength)
            return Plain(line, start, token);

        var limit = timeLimit ?? LineTimeLimit;
        var result = TokenizeWithin(grammar, line, start, limit);
        if (result == null && TakeRetry(grammar))
            result = TokenizeWithin(grammar, line, start, limit);
        if (result == null)
            return Plain(line, start, token);

        for (int i = 0; i < result.Tokens.Length; i++)
        {
            int from = result.Tokens[i].StartIndex;
            int to = i + 1 < result.Tokens.Length
                ? result.Tokens[i + 1].StartIndex
                : line.Length;
            to = Math.Min(to, line.Length);

            if (from >= to)
                continue;

            token(line.Span[from..to].ToString(), result.Tokens[i].Scopes);
        }
        return result.RuleStack;
    }

    // The line's tokens, or null when the grammar was stopped by the limit: it then returns the tokens it found so far,
    // without saying it stopped.
    private static ITokenizeLineResult? TokenizeWithin(IGrammar grammar, ReadOnlyMemory<char> line, IStateStack? start, TimeSpan limit)
    {
        var watch = Stopwatch.StartNew();
        // Implicit ReadOnlyMemory<char> → LineText conversion, without copying the line.
        var result = grammar.TokenizeLine(line, start, limit);
        return watch.Elapsed >= limit ? null : result;
    }

    private static bool TakeRetry(IGrammar grammar)
    {
        var used = RetriesUsed.GetOrCreateValue(grammar);
        return Interlocked.Increment(ref used.Value) <= CompileRetries;
    }

    private static IStateStack Plain(ReadOnlyMemory<char> line, IStateStack? start, Action<string, IList<string>> token)
    {
        if (!line.IsEmpty)
            token(line.ToString(), []);
        return start ?? StateStack.NULL;
    }

    internal IBrush? GetBrush(IList<string> scopes)
    {
        var rules = _theme.Match(scopes);
        if (rules.Count == 0 || rules[0].foreground == 0)
            return null;

        var hex = _theme.GetColor(rules[0].foreground);
        if (string.IsNullOrEmpty(hex))
            return null;

        if (!_brushCache.TryGetValue(hex, out var brush))
            _brushCache[hex] = brush = new ImmutableSolidColorBrush(Color.Parse(hex));
        return brush;
    }
}
