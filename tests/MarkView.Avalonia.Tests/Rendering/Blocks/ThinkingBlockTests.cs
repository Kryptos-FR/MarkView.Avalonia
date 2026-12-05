// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless.XUnit;
using Avalonia.Media;

using Markdig;

using MarkView.Avalonia.Parsing;
using MarkView.Avalonia.Rendering;
using MarkView.Avalonia.Rendering.Blocks;

using Xunit;

namespace MarkView.Avalonia.Tests.Rendering.Blocks;

/// <summary>
/// How <see cref="ThinkingBlockRenderer"/> writes a language model's reasoning: a folded block under a header,
/// and, while a streaming session renders it, an expanded block that shows the model is thinking.
/// </summary>
public class ThinkingBlockTests : RenderTestBase
{
    private const string Output = "<think>\nThe user wants **two** things.\n</think>\n\nHere they are.";

    /// <summary>A clock that only moves when told to.</summary>
    private sealed class ManualClock : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Advance(TimeSpan by) => _ticks += by.Ticks;
    }

    /// <summary>
    /// A renderer that renders the successive texts of a streaming session again into the same root panel,
    /// keeping what it recorded (fold states, thinking times) as a session does.
    /// </summary>
    private sealed class StreamingRenderer
    {
        private readonly MarkdownPipeline _pipeline;
        private bool _begun;

        public StreamingRenderer(ThinkingBlockOptions? options = null)
        {
            _pipeline = new MarkdownPipelineBuilder().UseThinkingBlocks(options).Build();
            Renderer = new AvaloniaRenderer { IsStreaming = true, TimeProvider = Clock };
            _pipeline.Setup(Renderer);
        }

        public AvaloniaRenderer Renderer { get; }

        public ManualClock Clock { get; } = new();

        public StackPanel Update(string markdown, bool final = false)
        {
            Renderer.IsStreaming = !final;
            var document = Markdown.Parse(markdown, _pipeline);
            if (!_begun)
            {
                _begun = true;
                return (StackPanel)Renderer.Render(document);
            }
            Renderer.RootPanel.Children.Clear();
            Renderer.Write(document);
            return Renderer.RootPanel;
        }
    }

    private static StackPanel RenderThinking(string markdown, ThinkingBlockOptions? options = null) =>
        Render(markdown, new MarkdownPipelineBuilder().UseThinkingBlocks(options).Build());

    private static Border Block(StackPanel root) =>
        Assert.IsType<Border>(root.Children[0]) is var block && block.Classes.Contains("markdown-thinking")
            ? block
            : throw new Xunit.Sdk.XunitException("The first block is not a thinking block.");

    private static TextBlock Header(Border block) =>
        Assert.IsType<FoldHeader>(Assert.IsType<StackPanel>(block.Child).Children[0]);

    private static Border Body(Border block) =>
        Assert.IsType<Border>(Assert.IsType<StackPanel>(block.Child).Children[1]);

    private static string Title(Border block) => ((Run)Header(block).Inlines!.Last()).Text!;

    private static CollapsibleAlert Fold(Border block) => CollapsibleAlert.Get(block)!;

    [AvaloniaFact]
    public void The_reasoning_is_markdown_folded_under_a_header_before_the_answer()
    {
        var root = RenderThinking(Output);

        Assert.Equal(2, root.Children.Count);
        var block = Block(root);
        Assert.DoesNotContain(":thinking", block.Classes);
        Assert.DoesNotContain(":expanded", block.Classes);
        Assert.False(Fold(block).IsExpanded);

        var header = Header(block);
        Assert.Contains("markdown-thinking-header", header.Classes);
        Assert.Equal(TextWrapping.Wrap, header.TextWrapping);
        Assert.Collection(header.Inlines!,
            inline => Assert.Contains("markdown-thinking-chevron", Assert.IsType<InlineUIContainer>(inline).Child!.Classes),
            inline => Assert.Equal(" ", Assert.IsType<Run>(inline).Text),
            inline => Assert.Equal("Thoughts", Assert.IsType<Run>(inline).Text));

        var body = Body(block);
        Assert.Contains("markdown-thinking-content", body.Classes);
        Assert.False(body.IsVisible);
        var paragraph = Assert.IsType<MarkdownSelectableTextBlock>(Assert.IsType<StackPanel>(body.Child).Children.Single());
        Assert.Contains(paragraph.Inlines!, inline => inline is Bold);

        Assert.IsType<MarkdownSelectableTextBlock>(root.Children[1]);
    }

    [AvaloniaFact]
    public void The_block_parts_get_their_control_themes()
    {
        var root = Render(Output, new MarkdownPipelineBuilder().UseThinkingBlocks().Build(), themed: true);

        var block = Block(root);
        Assert.NotNull(block.Theme);
        Assert.NotNull(Header(block).Theme);
        Assert.NotNull(Body(block).Theme);
        Assert.NotSame(block.Theme, Body(block).Theme);
    }

    [AvaloniaFact]
    public void Screen_readers_see_a_group_named_by_the_title()
    {
        var block = Block(RenderThinking(Output));

        var peer = ControlAutomationPeer.CreatePeerForElement(block);
        Assert.Equal(AutomationControlType.Group, peer.GetAutomationControlType());
        Assert.Equal("Thoughts", AutomationProperties.GetName(block));
        Assert.True(Header(block).Focusable);
    }

    [AvaloniaFact]
    public void An_empty_block_renders_nothing()
    {
        var root = RenderThinking("<think>\n\n</think>\n\nAnswer");

        Assert.IsType<MarkdownSelectableTextBlock>(Assert.Single(root.Children));
    }

    [AvaloniaFact]
    public void Reasoning_cut_off_before_its_closing_tag_is_shown_as_complete_outside_a_session()
    {
        var block = Block(RenderThinking("<think>\nHalf a tho"));

        Assert.Equal("Thoughts", Title(block));
        Assert.DoesNotContain(":thinking", block.Classes);
        Assert.False(Fold(block).IsExpanded);
    }

    [AvaloniaFact]
    public void Titles_and_the_expanded_state_can_be_chosen()
    {
        var block = Block(RenderThinking(Output, new ThinkingBlockOptions { Title = "Raisonnement", ExpandWhenDone = true }));

        Assert.Equal("Raisonnement", Title(block));
        Assert.True(Fold(block).IsExpanded);
        Assert.True(Body(block).IsVisible);
    }

    [AvaloniaFact]
    public void A_bare_renderer_takes_the_options_from_the_pipeline()
    {
        var pipeline = new MarkdownPipelineBuilder().UseThinkingBlocks(new ThinkingBlockOptions { Title = "Notes" }).Build();
        var renderer = new AvaloniaRenderer();
        pipeline.Setup(renderer);

        renderer.Render(Markdown.Parse(Output, pipeline));

        var block = Assert.IsType<Border>(renderer.RootPanel.Children[0]);
        Assert.Equal("Notes", AutomationProperties.GetName(block));
    }

    [AvaloniaFact]
    public void A_renderer_without_a_thinking_renderer_is_left_as_it_is()
    {
        var pipeline = new MarkdownPipelineBuilder().UseThinkingBlocks().Build();
        var renderer = new AvaloniaRenderer();
        renderer.ObjectRenderers.RemoveAll(r => r is ThinkingBlockRenderer);

        pipeline.Setup(renderer);

        Assert.DoesNotContain(renderer.ObjectRenderers, r => r is ThinkingBlockRenderer);
    }

    // ── While a session streams ───────────────────────────────────────────────

    [AvaloniaFact]
    public void While_the_model_thinks_the_block_is_expanded_and_then_folds_away_with_the_time_it_took()
    {
        var session = new StreamingRenderer();

        var block = Block(session.Update("<think>\nThe user "));
        Assert.Equal("Thinking…", Title(block));
        Assert.Equal("Thinking…", AutomationProperties.GetName(block));
        Assert.Contains(":thinking", block.Classes);
        Assert.True(Fold(block).IsExpanded);

        session.Clock.Advance(TimeSpan.FromSeconds(7));
        Assert.Equal("Thinking…", Title(Block(session.Update("<think>\nThe user wants two things.\n"))));

        session.Clock.Advance(TimeSpan.FromSeconds(5));
        var root = session.Update("<think>\nThe user wants two things.\n</think>\n\nHere");
        block = Block(root);
        Assert.Equal("Thought for 12 seconds", Title(block));
        Assert.DoesNotContain(":thinking", block.Classes);
        Assert.False(Fold(block).IsExpanded);
        Assert.IsType<MarkdownSelectableTextBlock>(root.Children[1]);

        session.Clock.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal("Thought for 12 seconds", Title(Block(session.Update("<think>\nThe user wants two things.\n</think>\n\nHere they are.", final: true))));
    }

    [AvaloniaFact]
    public void Even_an_empty_block_shows_that_the_model_is_thinking()
    {
        var block = Block(new StreamingRenderer().Update("<think>\n"));

        Assert.Equal("Thinking…", Title(block));
        Assert.Empty(Assert.IsType<StackPanel>(Body(block).Child).Children);
    }

    [AvaloniaFact]
    public void A_block_whose_closing_tag_arrived_is_complete_while_the_session_goes_on()
    {
        var block = Block(new StreamingRenderer().Update("<think>\nIdea\n</think>\n\nAns"));

        Assert.Equal("Thoughts", Title(block));
        Assert.DoesNotContain(":thinking", block.Classes);
        Assert.False(Fold(block).IsExpanded);
    }

    [AvaloniaFact]
    public void Reasoning_whose_session_ends_before_the_closing_tag_shows_as_complete()
    {
        var session = new StreamingRenderer();
        session.Update("<think>\nHalf a tho");

        session.Clock.Advance(TimeSpan.FromSeconds(3));
        var block = Block(session.Update("<think>\nHalf a tho", final: true));

        Assert.Equal("Thought for 3 seconds", Title(block));
        Assert.DoesNotContain(":thinking", block.Classes);
    }

    [AvaloniaFact]
    public void Without_a_duration_title_the_complete_block_shows_its_title()
    {
        var session = new StreamingRenderer(new ThinkingBlockOptions { DurationTitle = null, ThinkingTitle = "Réflexion…" });
        Assert.Equal("Réflexion…", Title(Block(session.Update("<think>\nIdea"))));

        Assert.Equal("Thoughts", Title(Block(session.Update("<think>\nIdea\n</think>\n\nAnswer"))));
    }

    [AvaloniaFact]
    public void A_block_can_stay_collapsed_while_the_model_thinks()
    {
        var block = Block(new StreamingRenderer(new ThinkingBlockOptions { ExpandWhileThinking = false, ExpandWhenDone = true }).Update("<think>\nIdea"));

        Assert.False(Fold(block).IsExpanded);
    }

    [AvaloniaFact]
    public void A_block_the_reader_collapsed_while_the_model_thinks_stays_collapsed()
    {
        var session = new StreamingRenderer(new ThinkingBlockOptions { ExpandWhenDone = true });
        Fold(Block(session.Update("<think>\nIdea"))).Toggle();

        Assert.False(Fold(Block(session.Update("<think>\nIdea grows"))).IsExpanded);
        Assert.False(Fold(Block(session.Update("<think>\nIdea grows\n</think>\n\nAnswer"))).IsExpanded);
    }

    [AvaloniaFact]
    public void A_block_the_reader_expanded_again_stays_expanded_once_the_reasoning_is_complete()
    {
        var session = new StreamingRenderer();
        var fold = Fold(Block(session.Update("<think>\nIdea")));
        fold.Toggle();
        fold.Toggle();

        Assert.True(Fold(Block(session.Update("<think>\nIdea\n</think>\n\nAnswer"))).IsExpanded);
    }

    [AvaloniaFact]
    public void The_shell_changes_only_when_the_reasoning_completes()
    {
        var session = new StreamingRenderer();
        var renderer = session.Renderer;
        var thinking = new ThinkingBlockRenderer();
        var open = (ThinkingBlock)Markdown.Parse("<think>\nIdea", new MarkdownPipelineBuilder().UseThinkingBlocks().Build())[0];
        var closed = (ThinkingBlock)Markdown.Parse("<think>\nIdea\n</think>", new MarkdownPipelineBuilder().UseThinkingBlocks().Build())[0];

        Assert.Equal(true, thinking.ShellKey(renderer, open));
        Assert.Equal(false, thinking.ShellKey(renderer, closed));
        renderer.IsStreaming = false;
        Assert.Equal(false, thinking.ShellKey(renderer, open));
    }
}
