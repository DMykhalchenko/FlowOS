using FlowOS.Web.Help;
using Xunit;

namespace FlowOS.Tests.Component.Help;

// #9893 (D52-H3) — canon: docs/ui/pages/help/spec.md → «The source of an article». A half-read article would publish a wrong help page without a sound, so every malformed input must throw and name what is wrong.
public sealed class HelpArticleParserTests
{
    private const string Valid = """
        ---
        slug: pay-by-link
        title: Як оплатити за посиланням
        description: "Як оплатити заняття карткою: посилання, сума й оплата."
        role: learning
        section: Оплата
        route: /me/payments
        minutes: 2
        updated: 2026-11-09
        related: [book-a-class, create-series]
        steps:
          - title: Відкрийте посилання
            text: "Посилання приходить у повідомленні: торкніться його."
            selector: "a[href*='pay']"
          - title: Перевірте суму
            text: Сума й призначення — угорі.
            selector: .pay-amount
            route: /pay/abc
          - title: Оплатіть
            text: Оберіть картку й підтвердьте.
            selector: ".pay-submit"
        ---
        Коротко: оплата займає хвилину.
        """;

    [Fact]
    public void Parse_ReadsTheReleaseFlag_AndRefusesAValueThatIsNotAFlagName()
    {
        Assert.Null(HelpArticleParser.Parse(Valid).Flag);
        Assert.Equal("Release.Memberships.Gift", HelpArticleParser.Parse(Valid.Replace("minutes: 2", "minutes: 2\nflag: Release.Memberships.Gift")).Flag);

        var refused = Assert.Throws<FormatException>(() => HelpArticleParser.Parse(Valid.Replace("minutes: 2", "minutes: 2\nflag: on")));
        Assert.StartsWith("help.article.bad_flag", refused.Message);
    }

    [Fact]
    public void Parse_ReadsEveryFieldOfAValidArticle()
    {
        var article = HelpArticleParser.Parse(Valid);

        Assert.Equal("pay-by-link", article.Slug);
        Assert.Equal("Як оплатити за посиланням", article.Title);
        Assert.Equal("Як оплатити заняття карткою: посилання, сума й оплата.", article.Description);
        Assert.Equal(HelpRole.Learning, article.Role);
        Assert.Equal("Оплата", article.Section);
        Assert.Equal("/me/payments", article.Route);
        Assert.Equal(2, article.Minutes);
        Assert.Equal(new DateOnly(2026, 11, 9), article.Updated);
        Assert.Equal(["book-a-class", "create-series"], article.Related);
        Assert.Equal(3, article.StepCount);
        Assert.Equal("Коротко: оплата займає хвилину.", article.IntroMarkdown);
    }

    [Fact]
    public void Parse_NumbersStepsFromOne_AndKeepsQuotedSelectorsWhole()
    {
        var steps = HelpArticleParser.Parse(Valid).Steps;

        Assert.Equal([1, 2, 3], steps.Select(s => s.Number));
        Assert.Equal("a[href*='pay']", steps[0].Selector);
        Assert.Equal("Посилання приходить у повідомленні: торкніться його.", steps[0].Text);
        Assert.Null(steps[0].Route);
        Assert.Equal("/pay/abc", steps[1].Route);
    }

    [Fact]
    public void Parse_ReadsATemplatedStepRouteAndItsConcretePath()
    {
        var article = HelpArticleParser.Parse(Valid.Replace("    route: /pay/abc\n", "    route: /s/{slug}/classes\n    at: /s/demo-stand/classes\n", StringComparison.Ordinal));

        Assert.Equal("/s/{slug}/classes", article.Steps[1].Route);
        Assert.Equal("/s/demo-stand/classes", article.Steps[1].At);
    }

    [Fact]
    public void Parse_AcceptsLfAndCrlf()
    {
        var article = HelpArticleParser.Parse(Valid.Replace("\n", "\r\n", StringComparison.Ordinal));

        Assert.Equal(3, article.StepCount);
    }

    [Fact]
    public void Parse_RelatedIsOptional()
    {
        var article = HelpArticleParser.Parse(Valid.Replace("related: [book-a-class, create-series]\n", "", StringComparison.Ordinal));

        Assert.Empty(article.Related);
    }

    [Theory]
    [InlineData("slug: pay-by-link\n", "")]
    [InlineData("title: Як оплатити за посиланням\n", "")]
    [InlineData("description: \"Як оплатити заняття карткою: посилання, сума й оплата.\"\n", "")]
    [InlineData("role: learning\n", "")]
    [InlineData("route: /me/payments\n", "")]
    [InlineData("updated: 2026-11-09\n", "")]
    public void Parse_RejectsAMissingRequiredKey(string removed, string replacement)
    {
        var ex = Assert.Throws<FormatException>(() => HelpArticleParser.Parse(Valid.Replace(removed, replacement, StringComparison.Ordinal)));

        Assert.Contains("missing_key", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("role: learning", "role: admin", "bad_role")]
    [InlineData("route: /me/payments", "route: me/payments", "bad_route")]
    [InlineData("minutes: 2", "minutes: soon", "bad_minutes")]
    [InlineData("updated: 2026-11-09", "updated: 9.11.2026", "bad_date")]
    [InlineData("slug: pay-by-link", "slug: Pay_By_Link", "bad_slug")]
    [InlineData("related: [book-a-class, create-series]", "related: book-a-class", "bad_list")]
    [InlineData("minutes: 2", "minutes: 2\nstate: Host State", "bad_state")]
    public void Parse_RejectsAMalformedValue(string from, string to, string expected)
    {
        var ex = Assert.Throws<FormatException>(() => HelpArticleParser.Parse(Valid.Replace(from, to, StringComparison.Ordinal)));

        Assert.Contains(expected, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_ReadsTheOptionalStateOfTheCaptureRun_AndItsAbsenceIsNull()
    {
        Assert.Null(HelpArticleParser.Parse(Valid).State);

        var withState = HelpArticleParser.Parse(Valid.Replace("minutes: 2", "minutes: 2\nstate: student-payments", StringComparison.Ordinal));

        Assert.Equal("student-payments", withState.State);
    }

    [Fact]
    public void Parse_ReadsTheOptionalOverlaysInOrder_AndTheirAbsenceIsNull()
    {
        Assert.Null(HelpArticleParser.Parse(Valid).Overlays);

        var withOverlays = HelpArticleParser.Parse(Valid.Replace("minutes: 2", "minutes: 2\noverlays: [host-collaborations, stand-help-capture]", StringComparison.Ordinal));

        Assert.Equal(["host-collaborations", "stand-help-capture"], withOverlays.Overlays);
    }

    [Fact]
    public void Parse_RejectsAnOverlayThatIsNotAStateName()
    {
        var ex = Assert.Throws<FormatException>(() =>
            HelpArticleParser.Parse(Valid.Replace("minutes: 2", "minutes: 2\noverlays: [Host State]", StringComparison.Ordinal)));

        Assert.Contains("bad_state", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_RejectsFewerThanThreeSteps()
    {
        var twoSteps = Valid[..Valid.IndexOf("  - title: Оплатіть", StringComparison.Ordinal)] + "---\n";

        var ex = Assert.Throws<FormatException>(() => HelpArticleParser.Parse(twoSteps));

        Assert.Contains("step_count", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_RejectsMoreThanSixSteps()
    {
        var step = "  - title: Крок\n    text: Текст\n    selector: .x\n";
        var seven = "---\nslug: many\ntitle: T\nrole: space\nsection: S\nroute: /x\nminutes: 1\nupdated: 2026-11-09\nsteps:\n" + string.Concat(Enumerable.Repeat(step, 7)) + "---\n";

        var ex = Assert.Throws<FormatException>(() => HelpArticleParser.Parse(seven));

        Assert.Contains("step_count", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_RejectsAStepWithoutASelector()
    {
        var ex = Assert.Throws<FormatException>(() => HelpArticleParser.Parse(Valid.Replace("    selector: .pay-amount\n", "", StringComparison.Ordinal)));

        Assert.Contains("selector", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_RejectsADuplicateKey()
    {
        var ex = Assert.Throws<FormatException>(() => HelpArticleParser.Parse(Valid.Replace("minutes: 2", "minutes: 2\nminutes: 3", StringComparison.Ordinal)));

        Assert.Contains("duplicate", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("no frontmatter at all")]
    [InlineData("---\nslug: x\n")]
    public void Parse_RejectsAFileWithoutAClosedFrontmatter(string text) =>
        Assert.Throws<FormatException>(() => HelpArticleParser.Parse(text));

    [Theory]
    [InlineData("create-series", true)]
    [InlineData("a", true)]
    [InlineData("-lead", false)]
    [InlineData("trail-", false)]
    [InlineData("Upper", false)]
    [InlineData("under_score", false)]
    [InlineData("", false)]
    public void IsSlug_AcceptsLowercaseDigitsAndInnerHyphens(string value, bool expected) =>
        Assert.Equal(expected, HelpArticleParser.IsSlug(value));
}
