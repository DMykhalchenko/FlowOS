// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.ContentHub.Application;

// DEC-304 item 3 (D34-K-L2a, #7558): a version is announced at least fourteen days ahead, the one in force stays in force until the date,
// and at the date the announced one replaces it — not before.
public sealed class ActivateAnnouncedLegalDocumentsHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 4, 12, 0, 0, TimeSpan.Zero);
    // The publish handler reads the real clock; a date in 2099 is announced whatever day the test runs.
    private static readonly DateTimeOffset Far = new(2099, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly OperatorContext Operator = new(PlatformActorId.New());

    private static LegalDocument Version(int number, string? summary)
    {
        var document = LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Create(number), Now);
        document.SetTranslation(LocaleCode.Create("uk"), "Політика", new LegalBody("Текст"), Now, summary);
        document.SetTranslation(LocaleCode.Create("en"), "Policy", new LegalBody("Text"), Now, summary);
        return document;
    }

    private static LegalDocument InForce()
    {
        var document = Version(1, null);
        document.Publish(Now.AddDays(-60), Now);
        return document;
    }

    private static LegalDocument Announced(DateTimeOffset date)
    {
        var document = Version(2, "Змінено.");
        document.Publish(date, Now.AddDays(-20), previousVersionExists: true);
        return document;
    }

    private static ActivateAnnouncedLegalDocumentsHandler Sweep(InMemoryLegalDocumentRepository repository) =>
        new(repository, NullLogger<ActivateAnnouncedLegalDocumentsHandler>.Instance);

    [Fact]
    public async Task BeforeTheDate_NothingChanges_TheVersionInForceStays()
    {
        var current = InForce();
        var next = Announced(Now.AddMinutes(1));
        var repository = new InMemoryLegalDocumentRepository(current, next);

        var activated = await Sweep(repository).HandleAsync(new ActivateAnnouncedLegalDocumentsCommand(Now), CancellationToken.None);

        Assert.Equal(0, activated);
        Assert.Equal(LegalDocumentStatus.Published, current.Status);
        Assert.Equal(LegalDocumentStatus.Announced, next.Status);
        Assert.Equal(0, repository.SaveCount);
    }

    [Fact]
    public async Task AtTheDate_TheAnnouncedVersionReplacesTheOneInForce_InTwoOrderedSavesInOneTransaction()
    {
        var current = InForce();
        var date = Now.AddMinutes(-1);
        var next = Announced(date);
        var repository = new InMemoryLegalDocumentRepository(current, next);

        var activated = await Sweep(repository).HandleAsync(new ActivateAnnouncedLegalDocumentsCommand(Now), CancellationToken.None);

        Assert.Equal(1, activated);
        Assert.Equal(LegalDocumentStatus.Superseded, current.Status);
        Assert.Equal(LegalDocumentStatus.Published, next.Status);
        Assert.Equal(date, next.EffectiveFrom);
        Assert.Equal(1, repository.TransactionCount);
        Assert.Equal([true, true], repository.SavesInsideATransaction);
        // The supersede lands first: Postgres checks the one-published-per-kind index per statement.
        Assert.Equal((1, LegalDocumentStatus.Superseded), repository.SaveSnapshots[0].Single(s => s.Version == 1));
        Assert.Equal((2, LegalDocumentStatus.Announced), repository.SaveSnapshots[0].Single(s => s.Version == 2));
        Assert.Equal((2, LegalDocumentStatus.Published), repository.SaveSnapshots[1].Single(s => s.Version == 2));
    }

    [Fact]
    public async Task ASecondSweep_FindsNothingMoreToActivate()
    {
        var repository = new InMemoryLegalDocumentRepository(InForce(), Announced(Now.AddMinutes(-1)));
        var handler = Sweep(repository);
        await handler.HandleAsync(new ActivateAnnouncedLegalDocumentsCommand(Now), CancellationToken.None);

        var again = await handler.HandleAsync(new ActivateAnnouncedLegalDocumentsCommand(Now.AddHours(1)), CancellationToken.None);

        Assert.Equal(0, again);
    }

    [Fact]
    public async Task PublishingWithAFutureDate_AnnouncesIt_AndTheVersionInForceIsNotSuperseded()
    {
        var current = InForce();
        var draft = Version(2, "Змінено.");
        var repository = new InMemoryLegalDocumentRepository(current, draft);
        var date = Far;

        await new PublishLegalDocumentHandler(repository, new FixedTimeProvider(Now))
            .HandleAsync(new PublishLegalDocumentCommand(draft.Id, Operator, "a reason for the audit", date), CancellationToken.None);

        Assert.Equal(LegalDocumentStatus.Announced, draft.Status);
        Assert.Equal(LegalDocumentStatus.Published, current.Status);
    }

    [Fact]
    public async Task ASecondAnnouncementOfOneKind_IsRefused_WhileTheFirstWaits()
    {
        var current = InForce();
        var waiting = Announced(Far);
        var third = Version(3, "Ще змінено.");
        var repository = new InMemoryLegalDocumentRepository(current, waiting, third);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => new PublishLegalDocumentHandler(repository, new FixedTimeProvider(Now))
            .HandleAsync(new PublishLegalDocumentCommand(third.Id, Operator, "a reason for the audit", Far.AddDays(20)), CancellationToken.None));

        Assert.Equal("legal.announcement_pending", error.Message);
        Assert.Equal(LegalDocumentStatus.Draft, third.Status);
    }

    [Fact]
    public async Task AnImmediatePublishOfAnotherVersion_IsRefused_WhileOneWaits_AndTheVersionInForceStays()
    {
        var current = InForce();
        var waiting = Announced(Far);
        var third = Version(3, "Ще змінено.");
        var repository = new InMemoryLegalDocumentRepository(current, waiting, third);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => new PublishLegalDocumentHandler(repository, new FixedTimeProvider(Now))
            .HandleAsync(new PublishLegalDocumentCommand(third.Id, Operator, "a reason for the audit"), CancellationToken.None));

        Assert.Equal("legal.announcement_pending", error.Message);
        Assert.Equal(LegalDocumentStatus.Draft, third.Status);
        Assert.Equal(LegalDocumentStatus.Published, current.Status);
        Assert.Equal(LegalDocumentStatus.Announced, waiting.Status);
        Assert.Equal(0, repository.SaveCount);
    }

    [Fact]
    public async Task ADraftOpenedWhileAVersionWaits_FollowsItsNumber()
    {
        var repository = new InMemoryLegalDocumentRepository(InForce(), Announced(Now.AddDays(20)));

        var dto = await new DraftLegalDocumentVersionHandler(repository, new FixedTimeProvider(Now))
            .HandleAsync(new DraftLegalDocumentVersionCommand(LegalDocumentKind.PrivacyPolicy), CancellationToken.None);

        Assert.Equal(3, dto.Version);
    }
}
