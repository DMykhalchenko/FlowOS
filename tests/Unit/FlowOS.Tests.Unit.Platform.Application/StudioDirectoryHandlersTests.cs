using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Domain.Tenants;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public sealed class StudioDirectoryHandlersTests
{
    private static readonly OperatorContext Operator = new(PlatformActorId.New(), "corr-5978");

    [Fact]
    public async Task List_WithATerm_WritesTheSearchEntry_AfterTheRead_AndBeforeReturningAnyStudio()
    {
        var log = new List<string>();
        var (trail, audit) = Trail(log);
        var handler = new ListStudiosForOperatorHandler(new FakeStudios(log), trail);

        await handler.HandleAsync(new ListStudiosForOperatorQuery(Operator, "+380671234512"), CancellationToken.None);

        Assert.Equal(["list", "save"], log.ToArray());
        var entry = Assert.Single(audit.Entries);
        Assert.Equal(OperatorAuditActions.StudiosSearch, entry.Action);
        Assert.Equal(Operator.Actor, entry.ActorId);
        Assert.DoesNotContain("+380671234512", entry.SearchTerm, StringComparison.Ordinal);
    }

    [Fact]
    public async Task List_WithNoTerm_IsAQueueListCarryingNoPersonalData_AndWritesNoEntry()
    {
        var (trail, audit) = Trail([]);

        await new ListStudiosForOperatorHandler(new FakeStudios([]), trail)
            .HandleAsync(new ListStudiosForOperatorQuery(Operator, "   "), CancellationToken.None);

        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task List_WhenTheAuditWriteFails_ThrowsAnAuditFailure_SoNoDataIsReturned()
    {
        var log = new List<string>();
        var (trail, _) = Trail(log, failOnSave: true);

        await Assert.ThrowsAsync<OperatorAuditFailedException>(() =>
            new ListStudiosForOperatorHandler(new FakeStudios(log), trail)
                .HandleAsync(new ListStudiosForOperatorQuery(Operator, "olena"), CancellationToken.None));
    }

    [Fact]
    public async Task List_WhenTheReadFails_WritesNoEntry_AndIsNotReportedAsAnAuditFailure()
    {
        var (trail, audit) = Trail([]);
        var studios = new FakeStudios([]) { FailList = true };

        await Assert.ThrowsAsync<TimeoutException>(() =>
            new ListStudiosForOperatorHandler(studios, trail)
                .HandleAsync(new ListStudiosForOperatorQuery(Operator, "olena"), CancellationToken.None));

        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task List_ClampsThePageToTheCap()
    {
        var studios = new FakeStudios([]);
        var (trail, _) = Trail([]);

        await new ListStudiosForOperatorHandler(studios, trail)
            .HandleAsync(new ListStudiosForOperatorQuery(Operator, null, Skip: -5, Take: 10_000), CancellationToken.None);

        Assert.Equal((0, ListStudiosForOperatorQuery.MaxPageSize), studios.LastPage);
    }

    [Fact]
    public async Task Get_AnUnknownStudio_WritesNoEntry_BecauseNothingWasOpened()
    {
        var (trail, audit) = Trail([]);
        var handler = new GetStudioForOperatorHandler(new FakeStudios([]) { Studio = null }, NoSubscription(), trail);

        var detail = await handler.HandleAsync(new GetStudioForOperatorQuery(Operator, Guid.NewGuid()), CancellationToken.None);

        Assert.Null(detail);
        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task Get_AnExistingStudio_WritesExactlyOneOpenEntry_ForThatStudio()
    {
        var studio = new StudioCore(Guid.NewGuid(), "Дзеркало", "dzerkalo", TenantStatus.Suspended);
        var (trail, audit) = Trail([]);
        var handler = new GetStudioForOperatorHandler(new FakeStudios([]) { Studio = studio }, NoSubscription(), trail);

        var detail = await handler.HandleAsync(new GetStudioForOperatorQuery(Operator, studio.Id), CancellationToken.None);

        Assert.NotNull(detail);
        var entry = Assert.Single(audit.Entries);
        Assert.Equal(OperatorAuditActions.StudiosOpen, entry.Action);
        Assert.Equal(OperatorAuditSubjectKind.Studio, entry.SubjectKind);
        Assert.Equal(studio.Id, entry.SubjectId);
        Assert.Equal(studio.Id, entry.SubjectStudioId);
    }

    [Fact]
    public async Task Get_WhenTheAuditWriteFails_ReturnsNoDetail()
    {
        var studio = new StudioCore(Guid.NewGuid(), "Потік", "potik", TenantStatus.Active);
        var (trail, _) = Trail([], failOnSave: true);
        var handler = new GetStudioForOperatorHandler(new FakeStudios([]) { Studio = studio }, NoSubscription(), trail);

        await Assert.ThrowsAsync<OperatorAuditFailedException>(() =>
            handler.HandleAsync(new GetStudioForOperatorQuery(Operator, studio.Id), CancellationToken.None));
    }

    [Fact]
    public async Task Get_WhenASectionReadFails_WritesNoOpenEntry_BecauseNothingWasShown()
    {
        var studio = new StudioCore(Guid.NewGuid(), "Потік", "potik", TenantStatus.Active);
        var (trail, audit) = Trail([]);
        var handler = new GetStudioForOperatorHandler(
            new FakeStudios([]) { Studio = studio, FailOwners = true }, NoSubscription(), trail);

        await Assert.ThrowsAsync<TimeoutException>(() =>
            handler.HandleAsync(new GetStudioForOperatorQuery(Operator, studio.Id), CancellationToken.None));

        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task Get_ASuspendedStudioWithNoRecordedChange_HasAnEmptyHistory_NotAClaimNothingHappened()
    {
        var studio = new StudioCore(Guid.NewGuid(), "Ритм", "rytm", TenantStatus.Deactivated);
        var (trail, _) = Trail([]);
        var handler = new GetStudioForOperatorHandler(new FakeStudios([]) { Studio = studio }, NoSubscription(), trail);

        var detail = await handler.HandleAsync(new GetStudioForOperatorQuery(Operator, studio.Id), CancellationToken.None);

        Assert.Empty(detail!.StatusHistory);
        Assert.Equal(TenantStatus.Deactivated, detail.Studio.Status);
        Assert.Null(detail.Subscription);
    }

    private static ISubscriptionRepository NoSubscription()
    {
        var repository = Substitute.For<ISubscriptionRepository>();
        repository.FindBySubjectAsync(Arg.Any<SubscriptionSubject>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<Subscription?>(null));
        return repository;
    }

    private static (OperatorAuditTrail Trail, FakeAudit Audit) Trail(List<string> log, bool failOnSave = false)
    {
        var audit = new FakeAudit(log) { FailOnSave = failOnSave };
        return (new OperatorAuditTrail(audit), audit);
    }

    private sealed class FakeStudios : IPlatformAdminStudioRepository
    {
        private readonly List<string> _log;

        public FakeStudios(List<string> log) => _log = log;

        public StudioCore? Studio { get; init; }

        public bool FailList { get; init; }

        public bool FailOwners { get; init; }

        public (int Skip, int Take) LastPage { get; private set; }

        public Task<StudioPage> ListAsync(string? term, int skip, int take, CancellationToken cancellationToken)
        {
            _log.Add("list");
            LastPage = (skip, take);
            if (FailList)
                throw new TimeoutException("db timeout");
            return Task.FromResult(new StudioPage([], 0, new Dictionary<TenantStatus, int>()));
        }

        public Task<StudioCore?> FindAsync(Guid studioId, CancellationToken cancellationToken)
        {
            _log.Add("find");
            return Task.FromResult(Studio);
        }

        public Task<StudioOwners> ListOwnersAsync(Guid studioId, int cap, CancellationToken cancellationToken)
            => FailOwners ? throw new TimeoutException("db timeout") : Task.FromResult(new StudioOwners([], 0));

        public Task<IReadOnlyList<StudioStatusChange>> ListStatusChangesAsync(Guid studioId, int cap, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudioStatusChange>>([]);

        public Task<IReadOnlyDictionary<TenantStatus, int>> CountByStatusAsync(CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyDictionary<TenantStatus, int>>(new Dictionary<TenantStatus, int>());
    }

    private sealed class FakeAudit : IOperatorAuditRepository
    {
        private readonly List<string> _log;

        public FakeAudit(List<string> log) => _log = log;

        public List<OperatorAuditEntry> Entries { get; } = [];

        public bool FailOnSave { get; init; }

        public void Add(OperatorAuditEntry entry) => Entries.Add(entry);

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            _log.Add("save");
            return FailOnSave ? throw new InvalidOperationException("audit insert failed") : Task.CompletedTask;
        }

        public Task<bool> ExistsForSourceEventAsync(Guid sourceEventId, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<IReadOnlyList<OperatorAuditEntry>> ListAsync(
            OperatorAuditFilter filter, int skip, int take, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<OperatorAuditEntry>>([]);

        public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) => Task.FromResult(0);
    }
}
