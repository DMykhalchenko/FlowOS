using FlowOS.BuildingBlocks.Application.Platform;
using System.Globalization;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Web.Components.Pages.Platform.Legal;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// The authoring surface for the platform's legal instruments (#3553), against its canon spec
/// (<c>docs/ui/pages/platform/legal/spec.md</c>).
/// </summary>
/// <remarks>
/// Two of these assertions exist because a class diagram cannot state them and a screenshot cannot see
/// them: that a PUBLISHED version renders inert-but-readable rather than editable, and that
/// «+ Нова версія» is withheld exactly when the kind already has a draft. Both are the aggregate's
/// guards showing through the UI, and both are the shape of #2520 — offering an action the domain
/// refuses.
/// </remarks>
public sealed class LegalDocumentAuthoringPageTests : FlowOSTestContext
{
    private readonly FakeLegalDocumentAdminClient _client = new();

    // 2 December 2026, 10:00 in Kyiv: the first day a date can announce is 17 December (14 days on, then the next midnight).
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 8, 0, 0, TimeSpan.Zero);

    public LegalDocumentAuthoringPageTests()
    {
        Services.AddSingleton<ILegalDocumentAdminClient>(_client);
        Services.AddSingleton<TimeProvider>(new FixedClock(Now));
    }

    // ── #7558: a date of effect, and the announced state (boards PlatformLegal «Набуде чинності», PlatformLegalAnnounced) ──

    [Fact]
    public async Task Editor_ALaterVersion_OffersADate_FromTheFirstDayTheRuleAllows_AndPublishesItAsKyivMidnight()
    {
        var draft = DraftWithBothLocales(2, changeSummary: "Що змінилося");
        _client.Versions[LegalDocumentKind.PrivacyPolicy] = [draft];
        var cut = RenderEditor(draft.Id);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=le-effective]")));

        var field = cut.FindComponent<FlowDateTimeField>();
        Assert.Equal("2026-12-17T00:00", field.Instance.Min);
        Assert.True(field.Instance.DateOnlyMode);
        await cut.InvokeAsync(() => field.Instance.ValueChanged.InvokeAsync("2027-01-01T00:00"));
        cut.Find(".le-reason-in").Input("New retention period");
        cut.Find("button.le-key-prim").Click();

        cut.WaitForAssertion(() => Assert.Equal([new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.FromHours(2))], _client.PublishDates));
    }

    [Fact]
    public void Editor_ALaterVersionWithNoDate_PublishesAtOnce()
    {
        var draft = DraftWithBothLocales(2, changeSummary: "Що змінилося");
        _client.Versions[LegalDocumentKind.PrivacyPolicy] = [draft];
        var cut = RenderEditor(draft.Id);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=le-effective]")));

        cut.Find(".le-reason-in").Input("Typo fixed");
        cut.Find("button.le-key-prim").Click();

        cut.WaitForAssertion(() => Assert.Equal([(DateTimeOffset?)null], _client.PublishDates));
    }

    [Fact]
    public void Editor_AFirstVersion_IsOfferedNoDate()
    {
        var draft = DraftWithBothLocales(1);
        _client.Versions[LegalDocumentKind.PrivacyPolicy] = [draft];
        var cut = RenderEditor(draft.Id);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.le-key-prim")));

        Assert.Empty(cut.FindAll("[data-testid=le-effective]"));
    }

    [Fact]
    public void Editor_AnAnnouncedVersion_IsReadOnly_AndSaysWhenItTakesEffectAndWhatStaysInForce()
    {
        var announced = DraftWithBothLocales(4) with { Status = LegalDocumentStatus.Announced, EffectiveFrom = new DateTimeOffset(2026, 12, 31, 22, 0, 0, TimeSpan.Zero) };
        _client.Versions[LegalDocumentKind.PrivacyPolicy] = [announced];
        var cut = RenderEditor(announced.Id);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=le-effective-announced]")));

        var row = cut.Find("[data-testid=le-effective-announced]").TextContent;
        Assert.Contains("1 January 2027", row);
        Assert.Contains("v3 stays in force until this date", row);
        Assert.Equal("Announced", cut.Find(".le-pill").TextContent.Trim());
        Assert.Empty(cut.FindAll("button.le-key-prim"));
        Assert.Empty(cut.FindAll(".le-reason-in"));
        Assert.Empty(cut.FindAll("[data-testid=le-effective]"));
    }

    [Fact]
    public void List_AnAnnouncedVersion_CarriesItsOwnPill_NotTheDraftOne()
    {
        _client.Versions[LegalDocumentKind.PrivacyPolicy] = [DraftWithBothLocales(4) with { Status = LegalDocumentStatus.Announced, EffectiveFrom = Now.AddDays(30) }, Published(3)];

        var cut = RenderList();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".lg-pill-announced")));
        Assert.Equal("Announced", cut.Find(".lg-pill-announced").TextContent.Trim());
        Assert.Empty(cut.FindAll(".lg-pill-draft"));
    }

    // ── list ────────────────────────────────────────────────────────────────

    [Fact]
    public void List_RendersBothKinds_AsFlatDividedRows_NotCardsOrAToolbar()
    {
        _client.Versions[LegalDocumentKind.PrivacyPolicy] = [Published(3), Superseded(2)];
        _client.Versions[LegalDocumentKind.TermsOfService] = [Draft(1)];

        var cut = RenderList();

        cut.WaitForAssertion(() => Assert.Contains("lg-row", cut.Markup));
        Assert.Equal(3, cut.FindAll("a.lg-row").Count);
        Assert.Contains("lg-pill", cut.Markup);
        Assert.DoesNotContain("flow-panel", cut.Markup);
        Assert.DoesNotContain("flow-toolbar", cut.Markup);
        Assert.DoesNotContain("<table", cut.Markup);
    }

    /// <summary>
    /// A superseded version stays a link — hiding it would make "what did this person agree to"
    /// unanswerable from the product, which is the reason the aggregate versions at all.
    /// </summary>
    [Fact]
    public void List_SupersededVersion_IsStillALinkIntoTheEditor()
    {
        var superseded = Superseded(2);
        _client.Versions[LegalDocumentKind.PrivacyPolicy] = [Published(3), superseded];

        var cut = RenderList();

        cut.WaitForAssertion(() => Assert.Contains("lg-row", cut.Markup));
        var hrefs = cut.FindAll("a.lg-row").Select(r => r.GetAttribute("href")).ToList();
        Assert.Contains($"/platform/legal/{superseded.Id}", hrefs);
    }

    /// <summary>
    /// The create affordance is withheld for a kind that already has an open draft, because
    /// <c>DraftLegalDocumentVersionCommand</c> refuses a second one (<c>legal.draft_already_exists</c>).
    /// Both halves are asserted in one test on purpose: "the link is absent" passes for every reason a
    /// link could be absent, including a page that renders none at all.
    /// </summary>
    [Fact]
    public void List_OffersANewVersion_OnlyForTheKindWithNoOpenDraft()
    {
        _client.Versions[LegalDocumentKind.PrivacyPolicy] = [Published(1)];
        _client.Versions[LegalDocumentKind.TermsOfService] = [Draft(2), Superseded(1)];
        _client.Versions[LegalDocumentKind.PublicOffer] = [Draft(1)];
        _client.Versions[LegalDocumentKind.RefundPolicy] = [Draft(1)];
        // #6035 — a fifth kind, given a draft too so PrivacyPolicy stays the only one with none.
        _client.Versions[LegalDocumentKind.LicenceContract] = [Draft(1)];

        var cut = RenderList();

        cut.WaitForAssertion(() => Assert.Contains("lg-row", cut.Markup));
        Assert.Single(cut.FindAll("button.lg-add"));
    }

    [Fact]
    public void List_WithNoVersionsAtAll_NamesTheDegradedPublicPage()
    {
        var cut = RenderList();

        cut.WaitForAssertion(() => Assert.Contains("lg-state", cut.Markup));
        Assert.Contains("/privacy", cut.Markup);
        // Every kind can still be started from the empty state — not hardcoded to today's count (#6035
        // added a fifth), because the page itself iterates Enum.GetValues<LegalDocumentKind>().
        Assert.Equal(Enum.GetValues<LegalDocumentKind>().Length, cut.FindAll("button.lg-add").Count);
    }

    [Fact]
    public void List_LoadFailure_ShowsTheLocalizedSentence_NotTheRawCode()
    {
        _client.ThrowOnGetVersions = new InvalidOperationException("legal.not_found");

        var cut = RenderList();

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.DoesNotContain("legal.not_found", cut.Markup);
    }

    /// <summary>
    /// A signed-in Host is told the platform owns these documents — and no version query runs. The call
    /// counter is the control: without it, "the rows are absent" is equally explained by a page that
    /// loaded nothing for an unrelated reason.
    /// </summary>
    [Fact]
    public void List_WithoutThePlatformAdminPolicy_ShowsTheOwnershipState_AndQueriesNothing()
    {
        Services.AddSingleton<IPlatformAdminGate>(new DenyPlatformAdminGate());
        _client.Versions[LegalDocumentKind.PrivacyPolicy] = [Published(1)];

        var cut = RenderList();

        cut.WaitForAssertion(() => Assert.Contains("lg-state", cut.Markup));
        Assert.Equal(0, _client.GetVersionsCalls);
        Assert.DoesNotContain("lg-row", cut.Markup);
        var back = cut.Find("a.lg-add");
        Assert.Equal("/me/feed", back.GetAttribute("href"));
    }

    [Fact]
    public void List_StatusPill_RendersLocalizedText_NotTheRawEnumName()
    {
        WithUkrainianCulture(() =>
        {
            _client.Versions[LegalDocumentKind.PrivacyPolicy] = [Published(1)];

            var cut = RenderList();

            cut.WaitForAssertion(() => Assert.Contains("lg-pill-pub", cut.Markup));
            Assert.Contains("Опубліковано", cut.Markup);
            Assert.DoesNotContain(">Published<", cut.Markup);
        });
    }

    // ── editor ──────────────────────────────────────────────────────────────

    /// <summary>
    /// The load-bearing inversion against Content Hub: a published version's text stays fully readable
    /// and is not editable. The draft case in the same test is the control — "no input element" passes
    /// for a page that failed to render anything.
    /// </summary>
    [Fact]
    public void Editor_PublishedVersion_IsReadOnlyButStillReadable_WhereADraftIsEditable()
    {
        var published = Published(3, "Політика приватності", "## Які дані ми обробляємо");
        _client.Versions[LegalDocumentKind.PrivacyPolicy] = [published];

        var readOnly = RenderEditor(published.Id);
        readOnly.WaitForAssertion(() => Assert.Contains("le-fld", readOnly.Markup));
        Assert.Empty(readOnly.FindAll("input.le-fld-in"));
        Assert.Empty(readOnly.FindAll("textarea.le-fld-area"));
        Assert.Contains("## Які дані ми обробляємо", readOnly.Markup);
        Assert.Contains("le-note", readOnly.Markup);

        var draft = Draft(4, "Чернетка", "текст");
        _client.Versions[LegalDocumentKind.PrivacyPolicy] = [draft];

        var editable = RenderEditor(draft.Id);
        editable.WaitForAssertion(() => Assert.NotEmpty(editable.FindAll("input.le-fld-in")));
        Assert.NotEmpty(editable.FindAll("textarea.le-fld-area"));
        Assert.DoesNotContain("le-note", editable.Markup);
    }

    [Fact]
    public void Editor_PublishedVersion_OffersNoPublishKey_AndNeverASaveKey()
    {
        var published = Published(2);
        _client.Versions[LegalDocumentKind.PrivacyPolicy] = [published];

        var cut = RenderEditor(published.Id);

        cut.WaitForAssertion(() => Assert.Contains("le-dock", cut.Markup));
        Assert.Empty(cut.FindAll("button.le-key-prim"));
        // «Зберегти» is not a key on this surface at all — locale fields commit on blur.
        Assert.DoesNotContain("Зберегти", cut.Markup);
        Assert.DoesNotContain("Save", cut.Markup);
    }

    [Fact]
    public void Editor_DraftVersion_CommitsALocaleOnBlur_WithNoSaveKey()
    {
        var draft = Draft(1);
        _client.Versions[LegalDocumentKind.PrivacyPolicy] = [draft];

        var cut = RenderEditor(draft.Id);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input.le-fld-in")));

        cut.FindAll("input.le-fld-in")[0].Change("Політика приватності");

        cut.WaitForAssertion(() => Assert.Single(_client.SetTranslationCalls));
        Assert.Equal("Політика приватності", _client.SetTranslationCalls[0].Title);
        Assert.Empty(cut.FindAll("button[type=submit]"));
    }

    // #7534 (D32-K-L2, board PlatformLegal): «Що змінилося» is a field of each locale, committed on blur with the title and the body it sits beside.
    [Fact]
    public void Editor_DraftVersion_CommitsTheChangeSummaryOfALocale_WithItsTitleAndBody()
    {
        var draft = Draft(2, title: "Політика", body: "Текст");
        _client.Versions[LegalDocumentKind.PrivacyPolicy] = [draft];

        var cut = RenderEditor(draft.Id);
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='le-change-summary-uk']")));

        cut.Find("[data-testid='le-change-summary-uk']").Change("Додано Telegram.");

        cut.WaitForAssertion(() => Assert.Single(_client.SetTranslationCalls));
        Assert.Equal(("uk", "Додано Telegram."), _client.ChangeSummaries.Single());
        Assert.Equal(("uk", "Політика", "Текст"), _client.SetTranslationCalls.Single());
    }

    [Fact]
    public void Editor_ASummaryWithoutATitle_IsNotSent_AndSaysWhy()
    {
        var draft = Draft(2);
        _client.Versions[LegalDocumentKind.PrivacyPolicy] = [draft];

        var cut = RenderEditor(draft.Id);
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='le-change-summary-uk']")));

        cut.Find("[data-testid='le-change-summary-uk']").Change("Додано Telegram.");

        Assert.Empty(_client.SetTranslationCalls);
        Assert.NotEmpty(cut.FindAll(".flow-inline-message-error"));
    }

    [Fact]
    public void Editor_PublishedVersion_ShowsItsSummary_ReadOnly()
    {
        var published = Published(3) with { Translations = [new LegalDocumentTranslationDto("uk", "Політика", "Текст", "Додано Telegram.")] };
        _client.Versions[LegalDocumentKind.PrivacyPolicy] = [published];

        var cut = RenderEditor(published.Id);

        cut.WaitForAssertion(() => Assert.Contains("Додано Telegram.", cut.Markup));
        Assert.Empty(cut.FindAll("[data-testid='le-change-summary-uk']"));
    }

    // A refusal from the publish rule reaches the author as a sentence, not as the key.
    [Fact]
    public void Editor_PublishRefusedForALackingSummary_ShowsTheSentenceNotTheKey()
    {
        var draft = DraftWithBothLocales(2);
        _client.Versions[LegalDocumentKind.PrivacyPolicy] = [draft];
        _client.ThrowOnPublish = new InvalidOperationException("legal.change_summary_required");

        var cut = RenderEditor(draft.Id);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".le-reason-in")));
        cut.Find(".le-reason-in").Input("a reason");
        cut.Find("button.le-key-prim").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".flow-inline-message-error")));
        Assert.DoesNotContain("legal.change_summary_required", cut.Markup);
    }

    /// <summary>
    /// Blurring a body with no title writes nothing — <c>LegalDocumentTranslation.Create</c> refuses it
    /// (<c>legal.title_required</c>) — and the author is told why instead of watching a silent no-op.
    /// </summary>
    [Fact]
    public void Editor_BodyWithoutATitle_IsNotSent_AndSaysWhy()
    {
        var draft = Draft(1);
        _client.Versions[LegalDocumentKind.PrivacyPolicy] = [draft];

        var cut = RenderEditor(draft.Id);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("textarea.le-fld-area")));

        cut.FindAll("textarea.le-fld-area")[0].Change("## текст без заголовка");

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.Empty(_client.SetTranslationCalls);
    }

    /// <summary>
    /// Committing the body after the title must carry BOTH — the aggregate replaces a locale wholesale,
    /// so a second commit that re-sends an empty title would wipe the first one. The half that did not
    /// change comes from the page's own state, not from the markup that rendered before the first
    /// commit landed.
    /// </summary>
    [Fact]
    public void Editor_CommittingTheBodyAfterTheTitle_SendsBoth_NotAnEmptyTitle()
    {
        var draft = Draft(1);
        _client.Versions[LegalDocumentKind.PrivacyPolicy] = [draft];

        var cut = RenderEditor(draft.Id);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input.le-fld-in")));

        cut.FindAll("input.le-fld-in")[0].Change("Політика приватності");
        cut.WaitForAssertion(() => Assert.Single(_client.SetTranslationCalls));

        cut.FindAll("textarea.le-fld-area")[0].Change("## Які дані");

        cut.WaitForAssertion(() => Assert.Equal(2, _client.SetTranslationCalls.Count));
        Assert.Equal("Політика приватності", _client.SetTranslationCalls[1].Title);
        Assert.Equal("## Які дані", _client.SetTranslationCalls[1].Body);
    }

    [Fact]
    public void Editor_PublishFailure_ShowsTheLocalizedSentence_NotTheRawCode()
    {
        var draft = DraftWithBothLocales(1);
        _client.Versions[LegalDocumentKind.PrivacyPolicy] = [draft];
        _client.ThrowOnPublish = new InvalidOperationException("legal.translation_required");

        var cut = RenderEditor(draft.Id);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.le-key-prim")));

        cut.Find(".le-reason-in").Input("the reason for the audit");
        cut.Find("button.le-key-prim").Click();

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.DoesNotContain("legal.translation_required", cut.Markup);
    }

    // DEC-306 (#7560, board PlatformLegal): publishing waits for the reason, and the reason travels with it.
    [Fact]
    public void Editor_PublishKey_IsActiveWithoutAReason_ShowsTheError_AndTheReasonTravelsWithThePublish()
    {
        var draft = DraftWithBothLocales(1);
        _client.Versions[LegalDocumentKind.PrivacyPolicy] = [draft];
        var cut = RenderEditor(draft.Id);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.le-key-prim")));

        Assert.False(cut.Find("button.le-key-prim").HasAttribute("disabled"));
        cut.Find("button.le-key-prim").Click();
        Assert.Empty(_client.PublishReasons);
        Assert.Single(cut.FindAll(".ffe"));

        cut.Find(".le-reason-in").Input("  Updated the receipt retention  ");
        Assert.False(cut.Find("button.le-key-prim").HasAttribute("disabled"));
        cut.Find("button.le-key-prim").Click();

        cut.WaitForAssertion(() => Assert.Equal(["  Updated the receipt retention  "], _client.PublishReasons));
    }

    // DEC-304 item 4 (D34-K-L2b, #7557; board PlatformLegal, row «Мови»): one language is not enough — the editor names the missing one and keeps the key inactive even with a reason.
    [Fact]
    public void Editor_DraftWithOneLocale_NamesTheMissingOne_AndKeepsThePublishKeyInactive()
    {
        var draft = Draft(1, title: "Політика", body: "Текст");
        _client.Versions[LegalDocumentKind.PrivacyPolicy] = [draft];

        var cut = RenderEditor(draft.Id);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".le-langs")));
        cut.Find(".le-reason-in").Input("a reason for the audit");

        Assert.Contains("UA ready", cut.Find("[data-testid=le-langs]").TextContent);
        Assert.Contains("EN missing", cut.Find("[data-testid=le-langs]").TextContent);
        Assert.Contains("EN", cut.Find("[data-testid=le-langs-hint]").TextContent);
        Assert.NotNull(cut.Find(".le-langs-bad"));
        Assert.True(cut.Find("button.le-key-prim").HasAttribute("disabled"));
        Assert.Empty(_client.PublishReasons);
    }

    [Fact]
    public void Editor_DraftWithBothLocales_ShowsBothReady_AndTheKeyFollowsTheReason()
    {
        var draft = DraftWithBothLocales(1);
        _client.Versions[LegalDocumentKind.PrivacyPolicy] = [draft];

        var cut = RenderEditor(draft.Id);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".le-langs")));

        Assert.Contains("UA ready", cut.Find("[data-testid=le-langs]").TextContent);
        Assert.Contains("EN ready", cut.Find("[data-testid=le-langs]").TextContent);
        Assert.Empty(cut.FindAll(".le-langs-bad"));
        Assert.Empty(cut.FindAll("[data-testid=le-langs-hint]"));
        cut.Find(".le-reason-in").Input("a reason for the audit");
        Assert.False(cut.Find("button.le-key-prim").HasAttribute("disabled"));
    }

    // The key the editor draws is not the only way in: a publish that reaches the server without both locales is refused by the aggregate, and the author reads a sentence.
    [Fact]
    public void LocaleMissing_HasASentenceInBothLanguages_NotTheRawCode()
    {
        Assert.DoesNotContain("legal.locale_missing", DomainErrorLocalizer.Localize("legal.locale_missing"));
    }

    /// <summary>
    /// A load that failed and a version that does not exist are different claims. Both halves are here
    /// because "the not-found copy is absent" passes for a page that rendered nothing at all.
    /// </summary>
    [Fact]
    public void Editor_LoadFailure_SaysSo_WhereAMissingIdSaysNotFound()
    {
        var draft = Draft(1);
        _client.Versions[LegalDocumentKind.PrivacyPolicy] = [draft];
        _client.ThrowOnGetVersions = new InvalidOperationException("legal.concurrent_change");

        var failed = RenderEditor(draft.Id);
        failed.WaitForAssertion(() => Assert.Contains("le-state", failed.Markup));
        // The localized sentence for the failure, not the raw code and not «not found».
        Assert.DoesNotContain("legal.concurrent_change", failed.Markup);
        Assert.Contains(DomainErrorLocalizer.Localize("legal.concurrent_change"), failed.Markup);

        _client.ThrowOnGetVersions = null;
        var missing = RenderEditor(Guid.NewGuid());
        missing.WaitForAssertion(() => Assert.Contains("le-state", missing.Markup));
        Assert.DoesNotContain(DomainErrorLocalizer.Localize("legal.concurrent_change"), missing.Markup);
    }

    [Fact]
    public void Editor_WithoutThePlatformAdminPolicy_ShowsTheOwnershipState_AndReadsNothing()
    {
        Services.AddSingleton<IPlatformAdminGate>(new DenyPlatformAdminGate());
        var draft = Draft(1);
        _client.Versions[LegalDocumentKind.PrivacyPolicy] = [draft];

        var cut = RenderEditor(draft.Id);

        cut.WaitForAssertion(() => Assert.Contains("le-state", cut.Markup));
        Assert.Equal(0, _client.GetVersionsCalls);
        Assert.Empty(cut.FindAll("input.le-fld-in"));
    }

    // ── fixtures ────────────────────────────────────────────────────────────

    private static LegalDocumentVersionDto Published(int version, string title = "Title", string body = "Body") =>
        new(Guid.NewGuid(), LegalDocumentKind.PrivacyPolicy, version, LegalDocumentStatus.Published,
            DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow,
            [new LegalDocumentTranslationDto("uk", title, body)]);

    private static LegalDocumentVersionDto Superseded(int version) =>
        new(Guid.NewGuid(), LegalDocumentKind.PrivacyPolicy, version, LegalDocumentStatus.Superseded,
            DateTimeOffset.UtcNow.AddDays(-30), DateTimeOffset.UtcNow.AddDays(-30), DateTimeOffset.UtcNow,
            [new LegalDocumentTranslationDto("uk", "Стара", "Старий текст")]);

    private static LegalDocumentVersionDto Draft(int version, string? title = null, string? body = null, string? changeSummary = null) =>
        new(Guid.NewGuid(), LegalDocumentKind.PrivacyPolicy, version, LegalDocumentStatus.Draft,
            null, null, DateTimeOffset.UtcNow,
            title is null ? [] : [new LegalDocumentTranslationDto("uk", title, body ?? string.Empty, changeSummary)]);

    private static LegalDocumentVersionDto DraftWithBothLocales(int version, string? changeSummary = null) =>
        Draft(version, title: "Політика", body: "Текст", changeSummary: changeSummary) with
        {
            Translations = [new("uk", "Політика", "Текст", changeSummary), new("en", "Policy", "Text", changeSummary)],
        };

    private static void WithUkrainianCulture(Action body)
    {
        var previous = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        var uk = new CultureInfo("uk");
        CultureInfo.CurrentCulture = uk;
        CultureInfo.CurrentUICulture = uk;
        try
        {
            body();
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = previous;
        }
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderList() =>
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<LegalDocumentsPage>());

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderEditor(Guid id) =>
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<LegalDocumentEditorPage>(editor => editor.Add(p => p.Id, id)));

    private static Task<AuthenticationState> AuthState() =>
        Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "0a0a0a0a-0000-4000-8000-00000000c0de")], "test"))));

    private sealed class DenyPlatformAdminGate : IPlatformAdminGate
    {
        public Task<bool> IsPlatformLegalAsync(Task<AuthenticationState>? authenticationStateTask) => IsPlatformAdminAsync(authenticationStateTask);

        public Task<bool> IsPlatformAdminAsync(Task<AuthenticationState>? authenticationStateTask)
            => Task.FromResult(false);
    }

    private sealed class FakeLegalDocumentAdminClient : ILegalDocumentAdminClient
    {
        public Dictionary<LegalDocumentKind, IReadOnlyList<LegalDocumentVersionDto>> Versions { get; } = [];
        public List<(string Locale, string Title, string Body)> SetTranslationCalls { get; } = [];
        public InvalidOperationException? ThrowOnGetVersions { get; set; }
        public InvalidOperationException? ThrowOnPublish { get; set; }
        public int GetVersionsCalls { get; private set; }

        public Task<IReadOnlyList<LegalDocumentVersionDto>> GetVersionsAsync(LegalDocumentKind kind, CancellationToken ct)
        {
            GetVersionsCalls++;
            if (ThrowOnGetVersions is not null) throw ThrowOnGetVersions;
            return Task.FromResult(Versions.TryGetValue(kind, out var list) ? list : []);
        }

        public Task<LegalDocumentVersionDto?> GetVersionAsync(Guid id, CancellationToken ct)
        {
            GetVersionsCalls++;
            if (ThrowOnGetVersions is not null) throw ThrowOnGetVersions;
            return Task.FromResult(Versions.Values.SelectMany(v => v).FirstOrDefault(v => v.Id == id));
        }

        public Task<LegalDocumentVersionDto> DraftAsync(LegalDocumentKind kind, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<LegalDocumentVersionDto> SetTranslationAsync(
            Guid id, string locale, string title, string bodyMarkdown, string? changeSummary, CancellationToken ct)
        {
            SetTranslationCalls.Add((locale, title, bodyMarkdown));
            ChangeSummaries.Add((locale, changeSummary));
            var current = Versions.Values.SelectMany(v => v).First(v => v.Id == id);
            var translations = current.Translations
                .Where(t => t.Locale != locale)
                .Append(new LegalDocumentTranslationDto(locale, title, bodyMarkdown, changeSummary))
                .ToList();
            return Task.FromResult(current with { Translations = translations });
        }

        public List<(string Locale, string? ChangeSummary)> ChangeSummaries { get; } = [];

        public List<string> PublishReasons { get; } = [];
        public List<DateTimeOffset?> PublishDates { get; } = [];

        public Task<LegalDocumentVersionDto> PublishAsync(Guid id, OperatorContext @operator, string reason, DateTimeOffset? effectiveFrom, CancellationToken ct)
        {
            PublishReasons.Add(reason);
            PublishDates.Add(effectiveFrom);
            if (ThrowOnPublish is not null) throw ThrowOnPublish;
            var current = Versions.Values.SelectMany(v => v).First(v => v.Id == id);
            return Task.FromResult(current with { Status = LegalDocumentStatus.Published });
        }
    }
}
