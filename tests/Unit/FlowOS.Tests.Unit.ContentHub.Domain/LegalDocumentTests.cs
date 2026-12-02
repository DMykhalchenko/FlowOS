using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.Events;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.ContentHub.Domain;

public sealed class LegalDocumentTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 3, 12, 0, 0, TimeSpan.Zero);
    private static readonly LocaleCode Uk = LocaleCode.Create("uk");
    private static readonly LocaleCode En = LocaleCode.Create("en");

    private static LegalDocument DraftWithText()
    {
        var document = LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Initial, Now);
        document.SetTranslation(Uk, "Політика приватності", new LegalBody("Текст"), Now);
        document.SetTranslation(En, "Privacy Policy", new LegalBody("Text"), Now);
        return document;
    }

    // #7534 (D32-K-L2, DEC-293) — «Що змінилося».
    [Fact]
    public void ChangeSummary_IsTrimmed_AndBlankMeansNoneWritten()
    {
        var document = DraftWithText();

        document.SetTranslation(Uk, "Політика", new LegalBody("Текст"), Now, "  Що змінилося.  ");
        Assert.Equal("Що змінилося.", document.FindTranslation(Uk)!.ChangeSummary);

        document.SetTranslation(Uk, "Політика", new LegalBody("Текст"), Now, "   ");
        Assert.Null(document.FindTranslation(Uk)!.ChangeSummary);
    }

    [Fact]
    public void ChangeSummary_LongerThanAPlate_IsRefusedNotCut()
    {
        var document = DraftWithText();

        var error = Assert.Throws<InvalidOperationException>(() =>
            document.SetTranslation(Uk, "Політика", new LegalBody("Текст"), Now, new string('a', LegalDocumentTranslation.ChangeSummaryMaxLength + 1)));

        Assert.Equal("legal.change_summary_too_long", error.Message);
        document.SetTranslation(Uk, "Політика", new LegalBody("Текст"), Now, new string('a', LegalDocumentTranslation.ChangeSummaryMaxLength));
    }

    [Fact]
    public void Publish_WhenAnEarlierVersionExists_NeedsASummaryInEveryTranslation()
    {
        var document = DraftWithText();
        document.SetTranslation(En, "Privacy", new LegalBody("Text"), Now, "Changed.");

        // uk has none, en has one: the first translation without a summary refuses.
        var error = Assert.Throws<InvalidOperationException>(() => document.Publish(Now, Now, previousVersionExists: true));
        Assert.Equal("legal.change_summary_required", error.Message);
        Assert.Equal(LegalDocumentStatus.Draft, document.Status);

        document.SetTranslation(Uk, "Політика", new LegalBody("Текст"), Now, "Змінено.");
        document.Publish(Now, Now, previousVersionExists: true);
        Assert.Equal(LegalDocumentStatus.Published, document.Status);
    }

    [Fact]
    public void Publish_OfTheFirstVersion_NeedsNoSummary()
    {
        var document = DraftWithText();

        document.Publish(Now, Now, previousVersionExists: false);

        Assert.Equal(LegalDocumentStatus.Published, document.Status);
        Assert.Null(document.FindTranslation(Uk)!.ChangeSummary);
    }

    [Fact]
    public void Draft_StartsUnpublishedWithNoEffectiveDate()
    {
        var document = LegalDocument.Draft(LegalDocumentKind.TermsOfService, DocumentVersion.Initial, Now);

        Assert.Equal(LegalDocumentStatus.Draft, document.Status);
        Assert.Null(document.EffectiveFrom);
        Assert.Null(document.PublishedAt);
        Assert.Contains(document.DomainEvents, e => e is LegalDocumentDrafted);
    }

    [Fact]
    public void Publish_SetsEffectiveDateAndRaisesEvent()
    {
        var document = DraftWithText();
        var effective = Now.AddDays(-1);

        document.Publish(effective, Now);

        Assert.Equal(LegalDocumentStatus.Published, document.Status);
        Assert.Equal(effective, document.EffectiveFrom);
        Assert.Equal(Now, document.PublishedAt);

        var published = Assert.Single(document.DomainEvents.OfType<LegalDocumentPublished>());
        Assert.Equal(effective, published.EffectiveFrom);
        Assert.Equal(DocumentVersion.Initial, published.Version);
    }

    [Fact]
    public void Publish_CarriesTheOperatorOnTheEvent_AndNoneWhenNobodyPublished()
    {
        var byOperator = DraftWithText();
        var bySystem = DraftWithText();
        var operatorId = FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New();

        byOperator.Publish(Now, Now, operatorId);
        bySystem.Publish(Now, Now);

        Assert.Equal(operatorId, Assert.Single(byOperator.DomainEvents.OfType<LegalDocumentPublished>()).OperatorId);
        Assert.Null(Assert.Single(bySystem.DomainEvents.OfType<LegalDocumentPublished>()).OperatorId);
    }

    [Fact]
    public void Publish_RefusesWithoutAnyTranslation()
    {
        var document = LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Initial, Now);

        var error = Assert.Throws<InvalidOperationException>(() => document.Publish(Now, Now));
        Assert.Equal("legal.translation_required", error.Message);
    }

    // DEC-304 item 4 (D34-K-L2b, #7557): one language is not enough.
    [Theory]
    [InlineData("uk")]
    [InlineData("en")]
    public void Publish_RefusesADraftWithOnlyOneRequiredLocale(string present)
    {
        var document = LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Initial, Now);
        document.SetTranslation(LocaleCode.Create(present), "Title", new LegalBody("Text"), Now);

        var error = Assert.Throws<InvalidOperationException>(() => document.Publish(Now, Now));

        Assert.Equal("legal.locale_missing", error.Message);
        Assert.Equal(LegalDocumentStatus.Draft, document.Status);
        Assert.Empty(document.DomainEvents.OfType<LegalDocumentPublished>());
    }

    [Fact]
    public void MissingRequiredLocales_NamesWhatIsStillToWrite_InTheOrderOfTheRequirement()
    {
        var document = LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Initial, Now);
        Assert.Equal([Uk, En], document.MissingRequiredLocales());

        document.SetTranslation(Uk, "Політика", new LegalBody("Текст"), Now);
        Assert.Equal([En], document.MissingRequiredLocales());

        document.SetTranslation(En, "Privacy", new LegalBody("Text"), Now);
        Assert.Empty(document.MissingRequiredLocales());
    }

    [Fact]
    public void Publish_AcceptsADraftWithBothLocales_AndAnExtraOneDoesNotReplaceARequiredOne()
    {
        var onlyExtra = LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Initial, Now);
        onlyExtra.SetTranslation(Uk, "Політика", new LegalBody("Текст"), Now);
        onlyExtra.SetTranslation(LocaleCode.Create("pl"), "Polityka", new LegalBody("Tekst"), Now);
        Assert.Equal("legal.locale_missing", Assert.Throws<InvalidOperationException>(() => onlyExtra.Publish(Now, Now)).Message);

        var both = DraftWithText();
        both.Publish(Now, Now);
        Assert.Equal(LegalDocumentStatus.Published, both.Status);
    }

    [Fact]
    public void Publish_RefusesAFutureEffectiveDate()
    {
        var document = DraftWithText();

        var error = Assert.Throws<InvalidOperationException>(() => document.Publish(Now.AddDays(1), Now));
        Assert.Equal("legal.effective_date_in_future", error.Message);
    }

    // DEC-304 item 3 (D34-K-L2a, #7558): a version that follows another is announced, and becomes the one in force at its date.
    private static LegalDocument DraftWithBothLocalesAndSummary()
    {
        var document = LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Create(2), Now);
        document.SetTranslation(Uk, "Політика", new LegalBody("Текст"), Now, "Змінено.");
        document.SetTranslation(En, "Policy", new LegalBody("Text"), Now, "Changed.");
        return document;
    }

    [Fact]
    public void Publish_WithADateAtLeastFourteenDaysAhead_AnnouncesTheVersionInsteadOfPublishingIt()
    {
        var document = DraftWithBothLocalesAndSummary();
        var date = Now + LegalDocument.MinimumAnnouncement;

        document.Publish(date, Now, previousVersionExists: true);

        Assert.Equal(LegalDocumentStatus.Announced, document.Status);
        Assert.Equal(date, document.EffectiveFrom);
        Assert.Equal(Now, document.PublishedAt);
        Assert.Equal(date, Assert.Single(document.DomainEvents.OfType<LegalDocumentPublished>()).EffectiveFrom);
    }

    [Fact]
    public void Publish_WithADateLessThanFourteenDaysAhead_IsRefused()
    {
        var document = DraftWithBothLocalesAndSummary();

        var error = Assert.Throws<InvalidOperationException>(
            () => document.Publish(Now + LegalDocument.MinimumAnnouncement - TimeSpan.FromMinutes(1), Now, previousVersionExists: true));

        Assert.Equal("legal.effective_date_too_soon", error.Message);
        Assert.Equal(LegalDocumentStatus.Draft, document.Status);
    }

    [Fact]
    public void Publish_OfAFirstVersionWithAFutureDate_IsStillRefused_BecauseThereIsNothingForItToWaitBehind()
    {
        var document = DraftWithText();

        var error = Assert.Throws<InvalidOperationException>(
            () => document.Publish(Now.AddDays(30), Now, previousVersionExists: false));

        Assert.Equal("legal.effective_date_in_future", error.Message);
    }

    [Fact]
    public void Activate_BeforeTheDate_IsRefused_AndAtTheDateMakesTheVersionPublished()
    {
        var document = DraftWithBothLocalesAndSummary();
        var date = Now.AddDays(20);
        document.Publish(date, Now, previousVersionExists: true);
        document.ClearDomainEvents();

        var error = Assert.Throws<InvalidOperationException>(() => document.Activate(date - TimeSpan.FromSeconds(1)));
        Assert.Equal("legal.activation_not_due", error.Message);
        Assert.Equal(LegalDocumentStatus.Announced, document.Status);

        document.Activate(date);

        Assert.Equal(LegalDocumentStatus.Published, document.Status);
        Assert.Equal(date, Assert.Single(document.DomainEvents.OfType<LegalDocumentActivated>()).EffectiveFrom);
    }

    [Fact]
    public void Activate_OfAVersionThatIsNotAnnounced_IsAnInvalidTransition()
    {
        var published = DraftWithText();
        published.Publish(Now, Now);

        Assert.Equal("legal.invalid_status_transition", Assert.Throws<InvalidOperationException>(() => published.Activate(Now)).Message);
        Assert.Equal("legal.invalid_status_transition", Assert.Throws<InvalidOperationException>(() => DraftWithText().Activate(Now)).Message);
    }

    [Fact]
    public void AnAnnouncedVersion_CannotBeEdited_AndCannotBePublishedAgain()
    {
        var document = DraftWithBothLocalesAndSummary();
        document.Publish(Now.AddDays(20), Now, previousVersionExists: true);

        Assert.Equal("legal.document_is_published", Assert.Throws<InvalidOperationException>(
            () => document.SetTranslation(Uk, "Інше", new LegalBody("Інше"), Now)).Message);
        Assert.Equal("legal.invalid_status_transition", Assert.Throws<InvalidOperationException>(
            () => document.Publish(Now, Now, previousVersionExists: true)).Message);
    }

    [Fact]
    public void Publish_RefusesASecondTime()
    {
        var document = DraftWithText();
        document.Publish(Now, Now);

        var error = Assert.Throws<InvalidOperationException>(() => document.Publish(Now, Now));
        Assert.Equal("legal.invalid_status_transition", error.Message);
    }

    // The rule the whole aggregate exists for: text somebody consented to cannot be rewritten under
    // them. If this ever passes, a published policy is editable in place and every consent record
    // pointing at this version silently refers to different words.
    [Fact]
    public void SetTranslation_RefusesOncePublished()
    {
        var document = DraftWithText();
        document.Publish(Now, Now);

        var error = Assert.Throws<InvalidOperationException>(
            () => document.SetTranslation(Uk, "Змінено", new LegalBody("Інший текст"), Now));
        Assert.Equal("legal.document_is_published", error.Message);
    }

    [Fact]
    public void SetTranslation_ReplacesRatherThanDuplicatingTheSameLocale()
    {
        var document = DraftWithText();

        document.SetTranslation(Uk, "Оновлена назва", new LegalBody("Оновлений текст"), Now);

        Assert.Equal(2, document.Translations.Count);
        var translation = document.FindTranslation(Uk)!;
        Assert.Equal("Оновлена назва", translation.Title);
        Assert.Equal("Оновлений текст", translation.Body.Markdown);
    }

    [Fact]
    public void SetTranslation_KeepsLocalesSeparate()
    {
        var document = DraftWithText();
        document.SetTranslation(En, "Privacy Policy", new LegalBody("Text"), Now);

        Assert.Equal(2, document.Translations.Count);
        Assert.Equal("Privacy Policy", document.FindTranslation(En)!.Title);
        Assert.Equal("Політика приватності", document.FindTranslation(Uk)!.Title);
    }

    [Fact]
    public void Supersede_KeepsTheTextReadable()
    {
        var document = DraftWithText();
        document.Publish(Now, Now);

        document.Supersede(Now.AddDays(30));

        Assert.Equal(LegalDocumentStatus.Superseded, document.Status);
        // Still readable — a consent record taken against this version must still resolve to text.
        Assert.Equal(2, document.Translations.Count);
        Assert.Equal("Текст", document.FindTranslation(Uk)!.Body.Markdown);
        Assert.Contains(document.DomainEvents, e => e is LegalDocumentSuperseded);
    }

    [Fact]
    public void Supersede_RefusesOnADraft()
    {
        var document = DraftWithText();

        var error = Assert.Throws<InvalidOperationException>(() => document.Supersede(Now));
        Assert.Equal("legal.invalid_status_transition", error.Message);
    }

    [Fact]
    public void SetTranslation_RefusesAnEmptyTitle()
    {
        var document = LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Initial, Now);

        var error = Assert.Throws<InvalidOperationException>(
            () => document.SetTranslation(Uk, "   ", new LegalBody("Текст"), Now));
        Assert.Equal("legal.title_required", error.Message);
    }
}
