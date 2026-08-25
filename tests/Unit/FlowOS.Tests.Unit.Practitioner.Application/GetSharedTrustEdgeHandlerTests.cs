// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

// #4383 — owner ruling (2026-08-24): a participant may see the trust edge between themselves and a
// shared-event counterpart. Not the anonymous/public discovery signal DEC-035/036/037 forbid — Viewer
// here is always taken to be the caller's own actor (enforced by the Web endpoint reading it from
// claims; this handler itself trusts its caller, same convention as GetTrustLedgerQuery).
public sealed class GetSharedTrustEdgeHandlerTests
{
    private static readonly WeightConfigVersion Version = new("neutral-v1");

    [Fact]
    public async Task Handle_EntryWithBothViewerAndCounterpartAsSubjects_IsReturned()
    {
        var viewer = PlatformActorId.New();
        var counterpart = PlatformActorId.New();
        var viewerSubject = TrustSubjectRef.From(viewer);
        var counterpartSubject = TrustSubjectRef.From(counterpart);

        var ledger = TrustLedger.Open(viewer);
        ledger.AppendActEntry(TrustActType.SessionCompleted, new TrustDelta(1m), TrustMultiplier.Neutral(),
            viewerSubject, [viewerSubject, counterpartSubject], Version);

        var repo = new FakeTrustLedgerRepository();
        await repo.AddAsync(ledger, CancellationToken.None);

        var result = await new GetSharedTrustEdgeHandler(repo)
            .HandleAsync(new GetSharedTrustEdgeQuery(viewer, counterpart), CancellationToken.None);

        Assert.Single(result);
    }

    [Fact]
    public async Task Handle_EntryWithoutCounterpartAsSubject_IsExcluded()
    {
        var viewer = PlatformActorId.New();
        var counterpart = PlatformActorId.New();
        var someoneElse = TrustSubjectRef.From(PlatformActorId.New());
        var viewerSubject = TrustSubjectRef.From(viewer);

        var ledger = TrustLedger.Open(viewer);
        ledger.AppendActEntry(TrustActType.SessionCompleted, new TrustDelta(1m), TrustMultiplier.Neutral(),
            viewerSubject, [viewerSubject, someoneElse], Version);

        var repo = new FakeTrustLedgerRepository();
        await repo.AddAsync(ledger, CancellationToken.None);

        var result = await new GetSharedTrustEdgeHandler(repo)
            .HandleAsync(new GetSharedTrustEdgeQuery(viewer, counterpart), CancellationToken.None);

        Assert.Empty(result);
    }

    // The act's recipient (AppendActEntryHandler's single Actor) is not always the Viewer — the edge
    // must be reconstructed from BOTH ledgers, not just the viewer's own.
    [Fact]
    public async Task Handle_EntryOnlyOnCounterpartsLedger_IsStillReturned()
    {
        var viewer = PlatformActorId.New();
        var counterpart = PlatformActorId.New();
        var viewerSubject = TrustSubjectRef.From(viewer);
        var counterpartSubject = TrustSubjectRef.From(counterpart);

        var ledger = TrustLedger.Open(counterpart);
        ledger.AppendActEntry(TrustActType.SessionCompleted, new TrustDelta(1m), TrustMultiplier.Neutral(),
            counterpartSubject, [viewerSubject, counterpartSubject], Version);

        var repo = new FakeTrustLedgerRepository();
        await repo.AddAsync(ledger, CancellationToken.None);

        var result = await new GetSharedTrustEdgeHandler(repo)
            .HandleAsync(new GetSharedTrustEdgeQuery(viewer, counterpart), CancellationToken.None);

        Assert.Single(result);
    }

    // A third actor asking about a relationship they are not part of gets nothing — they are not a
    // subject of any entry between the two real participants. This is the handler-level half of the
    // DoD's "a third actor cannot query a relationship they are not part of" — the Web-endpoint half is
    // that Viewer can never be anyone but the caller's own actor (TryGetActorId from claims).
    [Fact]
    public async Task Handle_ThirdActorNotAParticipant_ReturnsNothing_EvenAskingAboutARealRelationship()
    {
        var actorA = PlatformActorId.New();
        var actorB = PlatformActorId.New();
        var thirdActor = PlatformActorId.New();
        var subjectA = TrustSubjectRef.From(actorA);
        var subjectB = TrustSubjectRef.From(actorB);

        var ledger = TrustLedger.Open(actorA);
        ledger.AppendActEntry(TrustActType.SessionCompleted, new TrustDelta(1m), TrustMultiplier.Neutral(),
            subjectA, [subjectA, subjectB], Version);

        var repo = new FakeTrustLedgerRepository();
        await repo.AddAsync(ledger, CancellationToken.None);

        // The third actor asks about the edge between themselves and A — a relationship they are not
        // actually part of (only A and B share entries).
        var result = await new GetSharedTrustEdgeHandler(repo)
            .HandleAsync(new GetSharedTrustEdgeQuery(thirdActor, actorA), CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task Handle_ViewerEqualsCounterpart_Throws()
    {
        var actor = PlatformActorId.New();
        var repo = new FakeTrustLedgerRepository();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new GetSharedTrustEdgeHandler(repo).HandleAsync(new GetSharedTrustEdgeQuery(actor, actor), CancellationToken.None));

        Assert.Equal("trust.counterpart_must_differ_from_viewer", ex.Message);
    }

    [Fact]
    public async Task Handle_NeitherActorHasALedger_ReturnsEmpty_DoesNotThrow()
    {
        var repo = new FakeTrustLedgerRepository();

        var result = await new GetSharedTrustEdgeHandler(repo)
            .HandleAsync(new GetSharedTrustEdgeQuery(PlatformActorId.New(), PlatformActorId.New()), CancellationToken.None);

        Assert.Empty(result);
    }

    // Deduplicates by entry id — relevant if a future act shape ever appended mirrored entries to both
    // participants' ledgers for the same act (not the case today, but the handler must not double-count
    // if it ever becomes true, since it unions both ledgers' matching entries).
    [Fact]
    public async Task Handle_OrdersByOccurredAtDescending()
    {
        var viewer = PlatformActorId.New();
        var counterpart = PlatformActorId.New();
        var viewerSubject = TrustSubjectRef.From(viewer);
        var counterpartSubject = TrustSubjectRef.From(counterpart);

        var ledger = TrustLedger.Open(viewer);
        ledger.AppendActEntry(TrustActType.SessionCompleted, new TrustDelta(1m), TrustMultiplier.Neutral(),
            viewerSubject, [viewerSubject, counterpartSubject], Version);
        ledger.AppendActEntry(TrustActType.SessionCompleted, new TrustDelta(2m), TrustMultiplier.Neutral(),
            viewerSubject, [viewerSubject, counterpartSubject], Version);

        var repo = new FakeTrustLedgerRepository();
        await repo.AddAsync(ledger, CancellationToken.None);

        var result = await new GetSharedTrustEdgeHandler(repo)
            .HandleAsync(new GetSharedTrustEdgeQuery(viewer, counterpart), CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.True(result[0].OccurredAt >= result[1].OccurredAt);
    }
}
