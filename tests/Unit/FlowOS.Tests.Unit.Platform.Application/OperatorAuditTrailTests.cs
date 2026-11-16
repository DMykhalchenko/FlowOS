using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public sealed class OperatorAuditTrailTests
{
    private static readonly OperatorContext Operator = new(PlatformActorId.New(), "corr-9");

    [Fact]
    public void StageChange_StagesTheEntryWithoutSaving_SoTheCallersSaveCommitsBoth()
    {
        var repository = new FakeRepository();
        var studio = Guid.NewGuid();

        new OperatorAuditTrail(repository).StageChange(
            Operator, OperatorAuditActions.TenantsSuspend, OperatorAuditSubjectKind.Studio, studio, studio, "non-payment");

        var entry = Assert.Single(repository.Entries);
        Assert.Equal(Operator.Actor, entry.ActorId);
        Assert.Equal("corr-9", entry.CorrelationId);
        Assert.Equal(0, repository.SaveCount);
    }

    [Fact]
    public async Task RecordChangeFromEvent_IsIdempotent_ARedeliveredEventWritesOneEntry()
    {
        var repository = new FakeRepository();
        var trail = new OperatorAuditTrail(repository);
        var eventId = Guid.NewGuid();
        var subject = Guid.NewGuid();

        for (var delivery = 0; delivery < 3; delivery++)
        {
            await trail.RecordChangeFromEventAsync(
                Operator, OperatorAuditActions.LegalPublish, OperatorAuditSubjectKind.LegalDocument,
                subject, null, null, eventId, DateTimeOffset.UtcNow, CancellationToken.None);
        }

        Assert.Single(repository.Entries);
        Assert.Equal(eventId, repository.Entries[0].SourceEventId);
    }

    // DEC-306: an event written before the reason existed has an operator and none — the entry is written and says so; it is neither refused nor given a reason nobody typed.
    [Fact]
    public async Task RecordChangeFromEvent_WithNoReasonOnALegacyEvent_WritesTheTransitionalReason()
    {
        var repository = new FakeRepository();
        var trail = new OperatorAuditTrail(repository);

        await trail.RecordChangeFromEventAsync(
            Operator, OperatorAuditActions.LegalPublish, OperatorAuditSubjectKind.LegalDocument,
            Guid.NewGuid(), null, null, Guid.NewGuid(), new DateTimeOffset(2026, 11, 16, 9, 0, 0, TimeSpan.Zero), CancellationToken.None);

        Assert.Equal(OperatorAuditReason.NotCarriedByTheEvent, Assert.Single(repository.Entries).Reason);
    }

    [Fact]
    public async Task RecordSearch_FailingToSave_ThrowsSoTheReadCannotReturnUnaudited()
    {
        var repository = new FakeRepository { FailOnSave = true };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new OperatorAuditTrail(repository).RecordSearchAsync(
                Operator, OperatorAuditActions.UsersLookup, "+380671234512", CancellationToken.None));
    }

    [Fact]
    public async Task ListEntries_WritesItsOwnViewEntryBeforeReadingAnyRow()
    {
        var repository = new FakeRepository();

        await new ListOperatorAuditEntriesHandler(repository)
            .HandleAsync(new ListOperatorAuditEntriesQuery(Operator, new OperatorAuditFilter()), CancellationToken.None);

        Assert.Equal(["save", "list"], repository.CallOrder.Where(c => c is "save" or "list").ToArray());
        var view = Assert.Single(repository.Entries);
        Assert.Equal(OperatorAuditActions.AuditView, view.Action);
        Assert.Equal(OperatorAuditSubjectKind.AuditLog, view.SubjectKind);
    }

    [Fact]
    public async Task ListEntries_FailingToAuditTheView_ReturnsNoData()
    {
        var repository = new FakeRepository { FailOnSave = true };
        repository.Entries.Add(Seed());

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => new ListOperatorAuditEntriesHandler(repository)
            .HandleAsync(new ListOperatorAuditEntriesQuery(Operator, new OperatorAuditFilter()), CancellationToken.None));

        // The page tells "the log refused to be read unaudited" from "the read failed" by this key alone.
        Assert.Equal(ListOperatorAuditEntriesHandler.ViewNotRecorded, refused.Message);
        Assert.DoesNotContain("list", repository.CallOrder);
    }

    [Fact]
    public async Task ListEntries_SaysWhenItIsTruncated_PagingPastOnePage()
    {
        var repository = new FakeRepository();
        for (var i = 0; i < 5; i++)
            repository.Entries.Add(Seed());
        var handler = new ListOperatorAuditEntriesHandler(repository);

        var first = await handler.HandleAsync(
            new ListOperatorAuditEntriesQuery(Operator, new OperatorAuditFilter(), Skip: 0, Take: 2), CancellationToken.None);
        var last = await handler.HandleAsync(
            new ListOperatorAuditEntriesQuery(Operator, new OperatorAuditFilter(), Skip: 4, Take: 4), CancellationToken.None);

        Assert.Equal(2, first.Items.Count);
        Assert.True(first.HasMore);
        Assert.False(last.HasMore);
    }

    [Fact]
    public async Task ListEntries_APageReadAgainstTheFirstsSnapshot_NeverRepeatsARow()
    {
        var repository = new FakeRepository();
        for (var i = 0; i < 120; i++)
            repository.Entries.Add(OperatorAuditEntry.RecordChange(
                Operator.Actor, OperatorAuditActions.TenantsActivate, OperatorAuditSubjectKind.Studio,
                Guid.NewGuid(), null, "a reason", null, DateTimeOffset.UtcNow.AddMinutes(-(i + 1))));
        var handler = new ListOperatorAuditEntriesHandler(repository);

        var first = await handler.HandleAsync(
            new ListOperatorAuditEntriesQuery(Operator, new OperatorAuditFilter(), Skip: 0, Take: 50), CancellationToken.None);
        await Task.Delay(Interaction);

        // CONTROL: read the next page WITHOUT the snapshot. Loading it wrote a new view entry at the top of the
        // newest-first log, so the first page's last row is pushed onto the second page — the defect. If this
        // stopped repeating, the assertions below would prove nothing.
        var unanchored = await handler.HandleAsync(
            new ListOperatorAuditEntriesQuery(Operator, new OperatorAuditFilter(), Skip: 50, Take: 50), CancellationToken.None);
        Assert.Equal(first.Items[^1].Id, unanchored.Items[0].Id);
        await Task.Delay(Interaction);

        var second = await handler.HandleAsync(
            new ListOperatorAuditEntriesQuery(Operator, new OperatorAuditFilter(), Skip: 50, Take: 50, AsOfUtc: first.AsOfUtc), CancellationToken.None);
        await Task.Delay(Interaction);
        var third = await handler.HandleAsync(
            new ListOperatorAuditEntriesQuery(Operator, new OperatorAuditFilter(), Skip: 100, Take: 50, AsOfUtc: first.AsOfUtc), CancellationToken.None);

        var ids = first.Items.Concat(second.Items).Concat(third.Items).Select(i => i.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        // 120 entries plus the first page's own view entry: the snapshot holds those and nothing later.
        Assert.Equal(121, ids.Count);
        Assert.False(third.HasMore);
        Assert.Equal(first.AsOfUtc, second.AsOfUtc);
    }

    [Fact]
    public async Task ListEntries_ASnapshotNeverWidensAUsersUpperBound()
    {
        var repository = new FakeRepository();
        var early = DateTimeOffset.UtcNow.AddDays(-2);
        repository.Entries.Add(OperatorAuditEntry.RecordChange(
            Operator.Actor, OperatorAuditActions.TenantsActivate, OperatorAuditSubjectKind.Studio, Guid.NewGuid(), null, "a reason", null, early.AddHours(-1)));
        repository.Entries.Add(OperatorAuditEntry.RecordChange(
            Operator.Actor, OperatorAuditActions.TenantsActivate, OperatorAuditSubjectKind.Studio, Guid.NewGuid(), null, "a reason", null, early.AddDays(1)));

        var page = await new ListOperatorAuditEntriesHandler(repository).HandleAsync(
            new ListOperatorAuditEntriesQuery(Operator, new OperatorAuditFilter(ToUtc: early)), CancellationToken.None);

        var only = Assert.Single(page.Items);
        Assert.True(only.OccurredAtUtc < early);
    }

    [Fact]
    public async Task Purge_DeletesByTheTwentyFourMonthCutoff_AndRecordsItselfWhenItDeletedSomething()
    {
        var repository = new FakeRepository { DeleteResult = 4 };
        var now = new DateTimeOffset(2026, 9, 21, 0, 0, 0, TimeSpan.Zero);

        var deleted = await new PurgeExpiredOperatorAuditEntriesHandler(repository).HandleAsync(now, CancellationToken.None);

        Assert.Equal(4, deleted);
        Assert.Equal(now.AddDays(-730), repository.Cutoff);
        var sweep = Assert.Single(repository.Entries);
        Assert.Equal(OperatorAuditActions.RetentionSweep, sweep.Action);
        Assert.Equal(OperatorAuditEntry.SystemActor, sweep.ActorId);
    }

    [Fact]
    public async Task Purge_ThatDeletedNothing_WritesNoEntry()
    {
        var repository = new FakeRepository { DeleteResult = 0 };

        await new PurgeExpiredOperatorAuditEntriesHandler(repository).HandleAsync(DateTimeOffset.UtcNow, CancellationToken.None);

        Assert.Empty(repository.Entries);
    }

    // A page turn is a person clicking: loads are milliseconds apart at the very least, never back to back.
    private static readonly TimeSpan Interaction = TimeSpan.FromMilliseconds(5);

    private static OperatorAuditEntry Seed() => OperatorAuditEntry.RecordChange(
        Operator.Actor, OperatorAuditActions.TenantsActivate, OperatorAuditSubjectKind.Studio,
        Guid.NewGuid(), null, "a reason", null, DateTimeOffset.UtcNow);

    private sealed class FakeRepository : IOperatorAuditRepository
    {
        public List<OperatorAuditEntry> Entries { get; } = [];
        public List<string> CallOrder { get; } = [];
        public int SaveCount { get; private set; }
        public bool FailOnSave { get; init; }
        public int DeleteResult { get; init; }
        public DateTimeOffset? Cutoff { get; private set; }

        public void Add(OperatorAuditEntry entry) => Entries.Add(entry);

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            CallOrder.Add("save");
            if (FailOnSave)
                throw new InvalidOperationException("audit insert failed");
            SaveCount++;
            return Task.CompletedTask;
        }

        public Task<bool> ExistsForSourceEventAsync(Guid sourceEventId, CancellationToken cancellationToken)
            => Task.FromResult(Entries.Any(e => e.SourceEventId == sourceEventId));

        public Task<IReadOnlyList<OperatorAuditEntry>> ListAsync(
            OperatorAuditFilter filter, int skip, int take, CancellationToken cancellationToken)
        {
            CallOrder.Add("list");
            // Honours what the real repository honours — the exclusive upper bound and newest-first order — so a
            // test of snapshot paging is about the handler's bound, not about this fake ignoring it.
            var rows = Entries.Where(e => filter.ToUtc is not { } to || e.OccurredAtUtc < to)
                .OrderByDescending(e => e.OccurredAtUtc).ThenByDescending(e => e.Id);
            return Task.FromResult<IReadOnlyList<OperatorAuditEntry>>([.. rows.Skip(skip).Take(take)]);
        }

        public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
        {
            Cutoff = cutoff;
            return Task.FromResult(DeleteResult);
        }
    }
}
