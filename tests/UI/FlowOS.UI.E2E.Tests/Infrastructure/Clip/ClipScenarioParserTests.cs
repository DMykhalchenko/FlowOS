// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Help;

namespace FlowOS.UI.E2E.Tests.Infrastructure.Clip;

public sealed class ClipScenarioParserTests
{
    private const string File = """
        ---
        name: first-class
        route: /spaces/demo/classes
        state: host-first-day
        overlays: [stand-help-capture]
        caption: not read by the tool
        steps:
          - id: open
            title: skipped too
            do: click .op-sheet-trigger ;; ?click .cookie-ok ;; fill input[name=title] = Ранкова йога
          - do: key Escape ;; scroll .list ;; scroll -300 ;; pause 800 ;; goto /spaces/demo
        ---
        a free text below the frontmatter is not read
        """;

    [Fact]
    public void Parse_ReadsTheKnownKeysAndSkipsTheOthers()
    {
        var scenario = ClipScenarioParser.Parse(File, "fallback");

        Assert.Equal("first-class", scenario.Name);
        Assert.Equal("/spaces/demo/classes", scenario.Route);
        Assert.Equal("host-first-day", scenario.State);
        Assert.Equal(["stand-help-capture"], scenario.Overlays);
        Assert.False(scenario.Student);
        Assert.Equal(2, scenario.Steps.Count);
    }

    [Fact]
    public void Parse_TakesTheStepIdFromItsKeyElseItsNumber()
    {
        var scenario = ClipScenarioParser.Parse(File, "fallback");

        Assert.Equal(["open", "2"], scenario.Steps.Select(s => s.Id));
    }

    [Fact]
    public void Parse_ReadsEveryKindOfAction()
    {
        var steps = ClipScenarioParser.Parse(File, "fallback").Steps;

        Assert.Equal(
            [
                new ClipAction(ClipActionKind.Click, ".op-sheet-trigger"),
                new ClipAction(ClipActionKind.Click, ".cookie-ok", Optional: true),
                new ClipAction(ClipActionKind.Fill, "input[name=title]", "Ранкова йога"),
            ],
            steps[0].Actions);
        Assert.Equal(
            [
                new ClipAction(ClipActionKind.Key, "Escape"),
                new ClipAction(ClipActionKind.Scroll, ".list"),
                new ClipAction(ClipActionKind.Scroll, Number: -300),
                new ClipAction(ClipActionKind.Pause, Number: 800),
                new ClipAction(ClipActionKind.Goto, "/spaces/demo"),
            ],
            steps[1].Actions);
    }

    [Fact]
    public void Parse_NamesTheTakeAfterTheFileWhenItGivesNoName()
    {
        var scenario = ClipScenarioParser.Parse("route: /a\nstate: host-first-day\n", "my-take");

        Assert.Equal("my-take", scenario.Name);
        Assert.Empty(scenario.Steps);
    }

    [Theory]
    [InlineData("state: host-first-day\n", "clip.missing_key: 'route'")]
    [InlineData("route: /a\n", "clip.missing_key: 'state'")]
    [InlineData("route: a\nstate: s\n", "clip.bad_route")]
    [InlineData("route: /a\nstate: s\nnot a key value line\n", "line 3")]
    [InlineData("route: /a\nstate: s\nsteps:\n  - do: tap .x\n", "clip.bad_action")]
    [InlineData("route: /a\nstate: s\nsteps:\n  - do: ?fill .x = y\n", "only click may be optional")]
    [InlineData("route: /a\nstate: s\nsteps:\n  - do: goto spaces\n", "clip.bad_action")]
    [InlineData("route: /a\nstate: s\nsteps:\n  - do: pause soon\n", "pause takes milliseconds")]
    public void Parse_RefusesWhatItCannotRead(string text, string expected)
    {
        var error = Assert.Throws<FormatException>(() => ClipScenarioParser.Parse(text, "take"));

        Assert.Contains(expected, error.Message);
    }

    [Fact]
    public void FromArticle_WalksOneContinuousPassAndPausesAfterEachStep()
    {
        var article = Article(("1", null), ("2", "click .a"), ("3", "click .a ;; fill .b = x"));

        var scenario = ClipScenario.FromArticle(article);

        Assert.Equal(["1", "2", "3"], scenario.Steps.Select(s => s.Id));
        Assert.Equal(
            [new ClipAction(ClipActionKind.Click, ".a"), new ClipAction(ClipActionKind.Pause, Number: ClipScenario.PauseAfterArticleStepMs)],
            scenario.Steps[1].Actions);
        Assert.Equal(
            [new ClipAction(ClipActionKind.Fill, ".b", "x"), new ClipAction(ClipActionKind.Pause, Number: ClipScenario.PauseAfterArticleStepMs)],
            scenario.Steps[2].Actions);
    }

    [Fact]
    public void FromArticle_RefusesAChainThatDoesNotContinueTheOneBefore()
    {
        var article = Article(("1", "click .a"), ("2", "click .b"), ("3", "click .b ;; click .c"));

        var error = Assert.Throws<FormatException>(() => ClipScenario.FromArticle(article));

        Assert.Contains("step 2", error.Message);
    }

    private static HelpArticle Article(params (string Title, string? Do)[] steps) =>
        new(
            "demo-article",
            "Demo",
            "What the demo article is about.",
            HelpRole.Teaching,
            "Classes",
            "/spaces/demo/classes",
            3,
            new DateOnly(2026, 11, 30),
            [],
            [.. steps.Select((s, i) => new HelpStep(i + 1, s.Title, "text", ".x", null, null, s.Do))],
            string.Empty,
            State: "host-first-day");
}
