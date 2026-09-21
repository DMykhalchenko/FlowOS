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

        await Assert.ThrowsAsync<InvalidOperationException>(() => new ListOperatorAuditEntriesHandler(repository)
            .HandleAsync(new ListOperatorAuditEntriesQuery(Operator, new OperatorAuditFilter()), CancellationToken.None));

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

    private static OperatorAuditEntry Seed() => OperatorAuditEntry.RecordChange(
        Operator.Actor, OperatorAuditActions.TenantsActivate, OperatorAuditSubjectKind.Studio,
        Guid.NewGuid(), null, null, null, DateTimeOffset.UtcNow);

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
            return Task.FromResult<IReadOnlyList<OperatorAuditEntry>>([.. Entries.Skip(skip).Take(take)]);
        }

        public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
        {
            Cutoff = cutoff;
            return Task.FromResult(DeleteResult);
        }
    }
}
