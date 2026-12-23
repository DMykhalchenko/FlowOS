using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.ContentHub.Domain.Events;
using Xunit;

namespace FlowOS.Tests.Unit.ContentHub.Application;

/// <summary>
/// The authoring half of the legal-document lifecycle (#3567): draft → translate → publish.
/// </summary>
public class LegalDocumentAuthoringHandlersTests
{
    private static readonly OperatorContext Operator = new OperatorContext(PlatformActorId.From(Guid.Parse("0a0a0a0a-0000-4000-8000-00000000c0de")));

    private static readonly DateTimeOffset Now = new(2026, 8, 4, 12, 0, 0, TimeSpan.Zero);

    private static LegalDocument Published(int version = 1)
    {
        var document = Translated(LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Create(version), Now));
        document.Publish(Now, Now);
        return document;
    }

    private static LegalDocument Translated(LegalDocument document, string? changeSummary = null)
    {
        document.SetTranslation(LocaleCode.Create("uk"), "Політика приватності", new LegalBody("Текст"), Now, changeSummary);
        document.SetTranslation(LocaleCode.Create("en"), "Privacy Policy", new LegalBody("Text"), Now, changeSummary);
        return document;
    }

    // ── Draft ──────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Draft_OnAPlatformWithNothingPublished_OpensVersionOne()
    {
        var repository = new InMemoryLegalDocumentRepository();

        var result = await new DraftLegalDocumentVersionHandler(repository, new FixedTimeProvider(Now))
            .HandleAsync(new DraftLegalDocumentVersionCommand(LegalDocumentKind.PrivacyPolicy), CancellationToken.None);

        Assert.Equal(1, result.Version);
        Assert.Equal(LegalDocumentStatus.Draft, result.Status);
    }

    [Fact]
    public async Task Draft_OpensTheVersionAfterTheCurrentlyPublishedOne()
    {
        var repository = new InMemoryLegalDocumentRepository(Published(version: 3));

        var result = await new DraftLegalDocumentVersionHandler(repository, new FixedTimeProvider(Now))
            .HandleAsync(new DraftLegalDocumentVersionCommand(LegalDocumentKind.PrivacyPolicy), CancellationToken.None);

        Assert.Equal(4, result.Version);
    }

    // Refused here rather than left to the (Kind, Version) unique index: two drafts opened against
    // DIFFERENT published versions carry different version numbers and BOTH persist, so the index would
    // not even catch it — the author would be left with two half-written policies and no rule for which wins.
    [Fact]
    public async Task Draft_RefusesASecondDraftOfTheSameKind()
    {
        var repository = new InMemoryLegalDocumentRepository(
            LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Initial, Now));
        var handler = new DraftLegalDocumentVersionHandler(repository, new FixedTimeProvider(Now));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new DraftLegalDocumentVersionCommand(LegalDocumentKind.PrivacyPolicy), CancellationToken.None));

        Assert.Equal("legal.draft_already_exists", error.Message);
        Assert.Equal(0, repository.SaveCount);
    }

    // The kinds are independent instruments: a Terms draft must not block a Privacy one. Without this,
    // the refusal above would read as "one draft per PLATFORM", which is a different and wrong rule.
    [Fact]
    public async Task Draft_OfAnotherKind_IsNotBlockedByAnOpenDraft()
    {
        var repository = new InMemoryLegalDocumentRepository(
            LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Initial, Now));

        var result = await new DraftLegalDocumentVersionHandler(repository, new FixedTimeProvider(Now))
            .HandleAsync(new DraftLegalDocumentVersionCommand(LegalDocumentKind.TermsOfService), CancellationToken.None);

        Assert.Equal(LegalDocumentKind.TermsOfService, result.Kind);
        Assert.Equal(1, result.Version);
    }

    // ── Translate ──────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task SetTranslation_WritesTheLocaleIntoTheDraft()
    {
        var draft = LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Initial, Now);
        var repository = new InMemoryLegalDocumentRepository(draft);

        var result = await new SetLegalDocumentTranslationHandler(repository, new FixedTimeProvider(Now)).HandleAsync(
            new SetLegalDocumentTranslationCommand(draft.Id, "uk", "Політика приватності", "Текст"),
            CancellationToken.None);

        var translation = Assert.Single(result.Translations);
        Assert.Equal("uk", translation.Locale);
        Assert.Equal("Політика приватності", translation.Title);
        Assert.Equal(1, repository.SaveCount);
    }

    [Fact]
    public async Task SetTranslation_OnAPublishedVersion_IsRefusedByTheAggregate()
    {
        var published = Published();
        var repository = new InMemoryLegalDocumentRepository(published);
        var handler = new SetLegalDocumentTranslationHandler(repository, new FixedTimeProvider(Now));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new SetLegalDocumentTranslationCommand(published.Id, "en", "Privacy Policy", "Rewritten"),
            CancellationToken.None));

        // Editing text somebody has already consented to would silently rewrite what they agreed to.
        Assert.Equal("legal.document_is_published", error.Message);
        Assert.Equal(0, repository.SaveCount);
    }

    [Fact]
    public async Task SetTranslation_OnAnUnknownId_Reports_NotFound()
    {
        var repository = new InMemoryLegalDocumentRepository();
        var handler = new SetLegalDocumentTranslationHandler(repository, new FixedTimeProvider(Now));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new SetLegalDocumentTranslationCommand(LegalDocumentId.New(), "uk", "T", "B"), CancellationToken.None));

        Assert.Equal("legal.not_found", error.Message);
    }

    // ── Publish ────────────────────────────────────────────────────────────────────────────────

    // THE test of this slice. At most one Published row per kind is a PARTIAL UNIQUE INDEX in the
    // database, which no aggregate and no in-memory fake can see — and Postgres checks it IMMEDIATELY,
    // per statement, not at commit. So one SaveChangesAsync is not enough: EF picks the order of its
    // UPDATEs, and publishing before superseding raises a raw 23505. Observed live, not reasoned about:
    // the first version of this handler did exactly one save, passed, and failed on the very next run of
    // the same integration test. Supersede first, publish second, both inside one transaction.
    [Fact]
    public async Task Publish_SupersedesThenPublishes_InThatOrder_InOneTransaction()
    {
        var current = Published(version: 1);
        var next = Translated(LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Create(2), Now), changeSummary: "Уточнено строки зберігання даних.");
        var repository = new InMemoryLegalDocumentRepository(current, next);

        var result = await new PublishLegalDocumentHandler(repository, new FixedTimeProvider(Now))
            .HandleAsync(new PublishLegalDocumentCommand(next.Id, Operator, "a reason for the audit"), CancellationToken.None);

        Assert.Equal(LegalDocumentStatus.Published, result.Status);
        Assert.Equal(LegalDocumentStatus.Superseded, current.Status);

        Assert.Equal(1, repository.TransactionCount);
        Assert.Equal(2, repository.SaveCount);
        Assert.All(repository.SavesInsideATransaction, inside => Assert.True(inside));

        // The ORDER, which is the half a final-state assertion cannot see: at the first save v1 is
        // already superseded and v2 is not yet published, so the index never sees two published rows.
        var first = repository.SaveSnapshots[0];
        Assert.Equal(LegalDocumentStatus.Superseded, first.Single(x => x.Version == 1).Status);
        Assert.Equal(LegalDocumentStatus.Draft, first.Single(x => x.Version == 2).Status);

        var second = repository.SaveSnapshots[1];
        Assert.Equal(LegalDocumentStatus.Published, second.Single(x => x.Version == 2).Status);
        Assert.Single(second, x => x.Status == LegalDocumentStatus.Published);
    }

    // #7534 (D32-K-L2): a version that follows another cannot go out without «Що змінилося» — and the refusal leaves the old one in force and saves nothing.
    [Fact]
    public async Task Publish_OfALaterVersionWithoutAChangeSummary_IsRefused_LeavesTheCurrentOneInForce_AndSavesNothing()
    {
        var current = Published(version: 1);
        var next = Translated(LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Create(2), Now));
        var repository = new InMemoryLegalDocumentRepository(current, next);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => new PublishLegalDocumentHandler(repository, new FixedTimeProvider(Now))
            .HandleAsync(new PublishLegalDocumentCommand(next.Id, Operator, "a reason for the audit"), CancellationToken.None));

        Assert.Equal("legal.change_summary_required", error.Message);
        Assert.Equal(LegalDocumentStatus.Draft, next.Status);
    }

    [Fact]
    public async Task SetTranslation_CarriesTheChangeSummaryIntoTheDraft()
    {
        var draft = LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Create(2), Now);
        var repository = new InMemoryLegalDocumentRepository(draft);

        var result = await new SetLegalDocumentTranslationHandler(repository, new FixedTimeProvider(Now)).HandleAsync(
            new SetLegalDocumentTranslationCommand(draft.Id, "uk", "Політика", "Текст", "  Нові строки.  "), CancellationToken.None);

        Assert.Equal("Нові строки.", Assert.Single(result.Translations).ChangeSummary);
    }

    // DEC-306 (#7560): the reason is asked for before anything changes — a blank one leaves the draft a draft and saves nothing.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Publish_WithoutAReason_IsRefused_LeavesTheDraft_AndSavesNothing(string? reason)
    {
        var draft = Translated(LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Initial, Now));
        var repository = new InMemoryLegalDocumentRepository(draft);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new PublishLegalDocumentHandler(repository, new FixedTimeProvider(Now))
            .HandleAsync(new PublishLegalDocumentCommand(draft.Id, Operator, reason!), CancellationToken.None));

        Assert.Equal("legal.reason_required", ex.Message);
        Assert.Equal(LegalDocumentStatus.Draft, draft.Status);
        Assert.Equal(0, repository.SaveCount);
    }

    [Fact]
    public async Task Publish_PutsTheTrimmedReasonOnTheEvent()
    {
        var draft = Translated(LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Initial, Now));
        var repository = new InMemoryLegalDocumentRepository(draft);

        await new PublishLegalDocumentHandler(repository, new FixedTimeProvider(Now))
            .HandleAsync(new PublishLegalDocumentCommand(draft.Id, Operator, "  Updated the receipt retention  "), CancellationToken.None);

        Assert.Equal("Updated the receipt retention", Assert.Single(draft.DomainEvents.OfType<LegalDocumentPublished>()).Reason);
    }

    [Fact]
    public async Task Publish_TheFirstEverVersion_HasNothingToSupersede()
    {
        var first = Translated(LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Initial, Now));
        var repository = new InMemoryLegalDocumentRepository(first);

        var result = await new PublishLegalDocumentHandler(repository, new FixedTimeProvider(Now))
            .HandleAsync(new PublishLegalDocumentCommand(first.Id, Operator, "a reason for the audit"), CancellationToken.None);

        Assert.Equal(LegalDocumentStatus.Published, result.Status);
        Assert.Equal(1, repository.SaveCount);
    }

    // A published version of ANOTHER kind must not be superseded by publishing this one — Terms and
    // Privacy are independent instruments, and this is the assertion that a kind filter is really applied.
    [Fact]
    public async Task Publish_LeavesTheOtherKindsPublishedVersionAlone()
    {
        var terms = Translated(LegalDocument.Draft(LegalDocumentKind.TermsOfService, DocumentVersion.Initial, Now));
        terms.Publish(Now, Now);
        var privacy = Translated(LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Initial, Now));
        var repository = new InMemoryLegalDocumentRepository(terms, privacy);

        await new PublishLegalDocumentHandler(repository, new FixedTimeProvider(Now))
            .HandleAsync(new PublishLegalDocumentCommand(privacy.Id, Operator, "a reason for the audit"), CancellationToken.None);

        Assert.Equal(LegalDocumentStatus.Published, terms.Status);
    }

    [Fact]
    public async Task Publish_AVersionWithNoTranslation_IsRefused_InsideTheTransaction()
    {
        var current = Published(version: 1);
        var empty = LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Create(2), Now);
        var repository = new InMemoryLegalDocumentRepository(current, empty);
        var handler = new PublishLegalDocumentHandler(repository, new FixedTimeProvider(Now));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new PublishLegalDocumentCommand(empty.Id, Operator, "a reason for the audit"), CancellationToken.None));

        Assert.Equal("legal.translation_required", error.Message);
        // The supersede WAS saved before the publish threw — that is the ordering the index forces. What
        // makes it safe is the transaction it happened inside, which rolls back; an in-memory fake cannot
        // model a rollback, so the real one is proved in LegalDocumentPublishTransactionTests.
        Assert.Equal(1, repository.TransactionCount);
        Assert.All(repository.SavesInsideATransaction, inside => Assert.True(inside));
    }

    [Fact]
    public async Task Publish_RepublishingTheCurrentVersion_IsRefused_NotSelfSuperseded()
    {
        var current = Published(version: 1);
        var repository = new InMemoryLegalDocumentRepository(current);
        var handler = new PublishLegalDocumentHandler(repository, new FixedTimeProvider(Now));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new PublishLegalDocumentCommand(current.Id, Operator, "a reason for the audit"), CancellationToken.None));

        Assert.Equal("legal.invalid_status_transition", error.Message);
        Assert.Equal(LegalDocumentStatus.Published, current.Status);
    }

    [Fact]
    public async Task Publish_AFutureEffectiveDate_IsRefused()
    {
        var draft = Translated(LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Initial, Now));
        var repository = new InMemoryLegalDocumentRepository(draft);
        var handler = new PublishLegalDocumentHandler(repository, new FixedTimeProvider(Now));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new PublishLegalDocumentCommand(draft.Id, Operator, "a reason for the audit", DateTimeOffset.UtcNow.AddDays(30)), CancellationToken.None));

        Assert.Equal("legal.effective_date_in_future", error.Message);
    }

    [Fact]
    public async Task Publish_ABackdatedEffectiveDate_IsAccepted()
    {
        var draft = Translated(LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Initial, Now));
        var repository = new InMemoryLegalDocumentRepository(draft);
        var backdated = Now.AddDays(-10);

        var result = await new PublishLegalDocumentHandler(repository, new FixedTimeProvider(Now))
            .HandleAsync(new PublishLegalDocumentCommand(draft.Id, Operator, "a reason for the audit", backdated), CancellationToken.None);

        Assert.Equal(backdated, result.EffectiveFrom);
    }

    // ── Versions query ─────────────────────────────────────────────────────────────────────────

    // Superseded versions are the reason the aggregate versions at all: a consent record points at the
    // version accepted, so hiding it from the only surface that lists versions makes "what did this
    // person agree to" unanswerable from the product.
    [Fact]
    public async Task Versions_ListsSupersededOnesToo_NewestFirst()
    {
        var old = Published(version: 1);
        old.Supersede(Now);
        var current = Published(version: 2);
        var repository = new InMemoryLegalDocumentRepository(old, current);

        var result = await new GetLegalDocumentVersionsQueryHandler(repository)
            .HandleAsync(new GetLegalDocumentVersionsQuery(LegalDocumentKind.PrivacyPolicy), CancellationToken.None);

        Assert.Equal([2, 1], result.Select(v => v.Version));
        Assert.Equal(LegalDocumentStatus.Superseded, result[1].Status);
    }

    [Fact]
    public async Task Versions_OfAKindWithNothingYet_IsEmpty_NotAnError()
    {
        var result = await new GetLegalDocumentVersionsQueryHandler(new InMemoryLegalDocumentRepository())
            .HandleAsync(new GetLegalDocumentVersionsQuery(LegalDocumentKind.TermsOfService), CancellationToken.None);

        Assert.Empty(result);
    }
}
