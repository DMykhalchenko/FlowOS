using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Identity;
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
        var handler = new ListStudiosForOperatorHandler(new FakeStudios(log), NoSubscription(), trail, TimeProvider.System);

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

        await new ListStudiosForOperatorHandler(new FakeStudios([]), NoSubscription(), trail, TimeProvider.System)
            .HandleAsync(new ListStudiosForOperatorQuery(Operator, "   "), CancellationToken.None);

        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task List_WhenTheAuditWriteFails_ThrowsAnAuditFailure_SoNoDataIsReturned()
    {
        var log = new List<string>();
        var (trail, _) = Trail(log, failOnSave: true);

        await Assert.ThrowsAsync<OperatorAuditFailedException>(() =>
            new ListStudiosForOperatorHandler(new FakeStudios(log), NoSubscription(), trail, TimeProvider.System)
                .HandleAsync(new ListStudiosForOperatorQuery(Operator, "olena"), CancellationToken.None));
    }

    [Fact]
    public async Task List_WhenTheReadFails_WritesNoEntry_AndIsNotReportedAsAnAuditFailure()
    {
        var (trail, audit) = Trail([]);
        var studios = new FakeStudios([]) { FailList = true };

        await Assert.ThrowsAsync<TimeoutException>(() =>
            new ListStudiosForOperatorHandler(studios, NoSubscription(), trail, TimeProvider.System)
                .HandleAsync(new ListStudiosForOperatorQuery(Operator, "olena"), CancellationToken.None));

        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task List_ClampsThePageToTheCap()
    {
        var studios = new FakeStudios([]);
        var (trail, _) = Trail([]);

        await new ListStudiosForOperatorHandler(studios, NoSubscription(), trail, TimeProvider.System)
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

    private static async Task<(string? Name, IStudioOwnerNameReader Reader)> OwnerNameOf(Guid asked, string? stored)
    {
        var studios = Substitute.For<IPlatformAdminStudioRepository>();
        var owner = new StudioOwner(Guid.Parse("11111111-1111-1111-1111-111111111111"), "o•••@example.com", null, AccountKeyShape.Email);
        studios.ListOwnersAsync(Arg.Any<Guid>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(new StudioOwners([owner], 1)));
        var reader = Substitute.For<IStudioOwnerNameReader>();
        reader.ReadAsync(Arg.Any<FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(stored));

        var name = await new GetStudioOwnerNameForOperatorHandler(studios, reader)
            .HandleAsync(new GetStudioOwnerNameForOperatorQuery(Operator, Guid.NewGuid(), asked), CancellationToken.None);
        return (name, reader);
    }

    [Fact]
    public async Task OwnerName_OfAnOwnerOfTheStudio_IsTheNameTheReaderHolds_Trimmed()
    {
        var (name, _) = await OwnerNameOf(Guid.Parse("11111111-1111-1111-1111-111111111111"), "  Остап Гнатів ");

        Assert.Equal("Остап Гнатів", name);
    }

    [Fact]
    public async Task OwnerName_OfAnAccountThatIsNotAnOwnerOfTheStudio_IsNull_AndNeverReadsThatPerson()
    {
        var (name, reader) = await OwnerNameOf(Guid.NewGuid(), "Хтось Інший");

        Assert.Null(name);
        await reader.DidNotReceiveWithAnyArgs().ReadAsync(default, default);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task OwnerName_OfAnOwnerWithNoProfileName_IsNull(string? stored)
    {
        var (name, _) = await OwnerNameOf(Guid.Parse("11111111-1111-1111-1111-111111111111"), stored);

        Assert.Null(name);
    }

    private static async Task<bool?> GraceOfferedFor(Action<Subscription> shape)
    {
        var studio = new StudioCore(Guid.NewGuid(), "Потік", "potik", TenantStatus.Active);
        var row = Subscription.StartTrial(
            SubscriptionSubject.Studio(new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(studio.Id)), SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-40), TimeSpan.FromDays(14));
        row.Activate(Now.AddDays(-30), Now);
        shape(row);
        var repository = NoSubscription();
        repository.FindBySubjectAsync(Arg.Any<SubscriptionSubject>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<Subscription?>(row));
        var (trail, _) = Trail([]);

        var detail = await new GetStudioForOperatorHandler(new FakeStudios([]) { Studio = studio }, repository, trail)
            .HandleAsync(new GetStudioForOperatorQuery(Operator, studio.Id), CancellationToken.None);
        return detail!.Subscription?.GraceOffered;
    }

    [Fact]
    public async Task Get_APastDueSubscription_OffersTheGrace()
        => Assert.True(await GraceOfferedFor(row => row.MarkPastDue(Now)));

    [Fact]
    public async Task Get_AnActiveSubscription_OffersNoGrace()
        => Assert.False(await GraceOfferedFor(_ => { }));

    [Fact]
    public async Task Get_AfterTheGraceWasGiven_OffersNoSecondOne()
        => Assert.False(await GraceOfferedFor(row =>
        {
            row.MarkPastDue(Now);
            row.GrantGrace(3, Now);
        }));

    [Fact]
    public async Task Get_ASubscriptionTheOperatorSuspended_OffersNoGrace()
        => Assert.False(await GraceOfferedFor(row => row.SuspendByOperator(Now)));

    // #7555 (D34-S1) — the chips: a studio grants Pro by the aggregate's own rule, and the directory only narrows by ids.
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static (Guid StudioId, Subscription Row) ProStudio()
    {
        var studio = Guid.NewGuid();
        var row = Subscription.StartTrial(
            SubscriptionSubject.Studio(new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(studio)), SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-1), TimeSpan.FromDays(14));
        return (studio, row);
    }

    private static ISubscriptionRepository SubscriptionsOf(params Subscription[] rows)
    {
        var repository = NoSubscription();
        repository.ListForStudiosAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Subscription>>(rows));
        return repository;
    }

    [Fact]
    public async Task List_TheProChip_NarrowsByTheStudiosThatGrantProRightNow_AndCountsThemAcrossAllStudios()
    {
        var (proId, proRow) = ProStudio();
        var expired = Subscription.StartTrial(
            SubscriptionSubject.Studio(new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(Guid.NewGuid())), SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-40), TimeSpan.FromDays(14));
        var (trail, _) = Trail([]);
        var studios = new FakeStudios([]);

        var page = await new ListStudiosForOperatorHandler(studios, SubscriptionsOf(proRow, expired), trail, new FixedClock())
            .HandleAsync(new ListStudiosForOperatorQuery(Operator, null, Filter: StudioListFilter.Pro), CancellationToken.None);

        Assert.Equal([proId], studios.LastNarrowing.Ids!.ToArray());
        Assert.Null(studios.LastNarrowing.Status);
        Assert.Equal(1, page.ProCount);
    }

    [Fact]
    public async Task List_TheSuspendedChip_NarrowsByStatus_NotByIds()
    {
        var (trail, _) = Trail([]);
        var studios = new FakeStudios([]);

        await new ListStudiosForOperatorHandler(studios, NoSubscription(), trail, new FixedClock())
            .HandleAsync(new ListStudiosForOperatorQuery(Operator, null, Filter: StudioListFilter.Suspended), CancellationToken.None);

        Assert.Equal(TenantStatus.Suspended, studios.LastNarrowing.Status);
        Assert.Null(studios.LastNarrowing.Ids);
    }

    [Fact]
    public async Task List_MarksEachRowWithTheTariffItGrantsRightNow()
    {
        var (proId, proRow) = ProStudio();
        var freeId = Guid.NewGuid();
        var (trail, _) = Trail([]);
        var studios = new FakeStudios([])
        {
            Rows =
            [
                new StudioListItem(proId, "Pro", "pro", TenantStatus.Active, 1, null, "Київ"),
                new StudioListItem(freeId, "Free", "free", TenantStatus.Active, 1, null),
            ],
        };

        var page = await new ListStudiosForOperatorHandler(studios, SubscriptionsOf(proRow), trail, new FixedClock())
            .HandleAsync(new ListStudiosForOperatorQuery(Operator, null), CancellationToken.None);

        Assert.True(page.Items.Single(i => i.Id == proId).HasPro);
        Assert.False(page.Items.Single(i => i.Id == freeId).HasPro);
    }

    private static ISubscriptionRepository NoSubscription()
    {
        var repository = Substitute.For<ISubscriptionRepository>();
        repository.FindBySubjectAsync(Arg.Any<SubscriptionSubject>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<Subscription?>(null));
        repository.ListForStudiosAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Subscription>>([]));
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

        public (TenantStatus? Status, IReadOnlyCollection<Guid>? Ids) LastNarrowing { get; private set; }

        public StudioListItem[] Rows { get; init; } = [];

        public Task<StudioPage> ListAsync(
            string? term, int skip, int take, TenantStatus? onlyStatus, IReadOnlyCollection<Guid>? onlyIds, CancellationToken cancellationToken)
        {
            _log.Add("list");
            LastPage = (skip, take);
            LastNarrowing = (onlyStatus, onlyIds);
            if (FailList)
                throw new TimeoutException("db timeout");
            return Task.FromResult(new StudioPage(Rows, Rows.Length, new Dictionary<TenantStatus, int>()));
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

        public Task<IReadOnlyList<ActiveStudioLocality>> ListActiveLocalitiesAsync(CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ActiveStudioLocality>>([]);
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
