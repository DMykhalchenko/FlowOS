using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Web.Admin;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #1911 — CollaborationDto now carries TenantName, resolved by CollaborationClient in one
// batch per distinct studio (mirrors StudentClient.GetFeedAsync / FeedSlotMapper), instead of
// CollaborationsPage doing its own per-render N-lookup loop against ITenantRepository.
public sealed class CollaborationClientTests
{
    [Fact]
    public async Task GetOwnCollaborationsAsync_PopulatesTenantName_ResolvingEachDistinctStudioOnce()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();
        var repository = new FakeStudioCollaborationRepository();
        await repository.AddAsync(StudioCollaboration.Invite(tenantA, actorId, new PractitionerProfileId(Guid.NewGuid()), CollaborationParty.Practitioner(actorId)), CancellationToken.None);
        await repository.AddAsync(StudioCollaboration.Invite(tenantA, actorId, new PractitionerProfileId(Guid.NewGuid()), CollaborationParty.Practitioner(actorId)), CancellationToken.None);
        await repository.AddAsync(StudioCollaboration.Invite(tenantB, actorId, new PractitionerProfileId(Guid.NewGuid()), CollaborationParty.Practitioner(actorId)), CancellationToken.None);

        var tenants = new FakeTenantRepository();
        tenants.Seed(tenantA, "Studio A");
        tenants.Seed(tenantB, "Studio B");

        var client = BuildClient(repository, tenants);

        var result = await client.GetOwnCollaborationsAsync(actorId, CancellationToken.None);

        Assert.Equal(3, result.Count);
        Assert.All(result.Where(c => c.TenantId == tenantA.Value), c => Assert.Equal("Studio A", c.TenantName));
        Assert.All(result.Where(c => c.TenantId == tenantB.Value), c => Assert.Equal("Studio B", c.TenantName));
        Assert.Equal(2, tenants.LookupCount); // one per distinct tenant, not one per collaboration
    }

    // #11449 — the repository returns the collaborations in no order, and «Де викладаю» keeps the first 20 of this list, so the order is by
    // the studio's name (a studio with no name last), and two rows of one studio keep one order.
    [Fact]
    public async Task GetOwnCollaborationsAsync_ReadsByStudioName_WhateverOrderTheStoreReturnsThem_ANamelessStudioLast()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantC = TenantId.New();
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();
        var nameless = TenantId.New();
        var repository = new FakeStudioCollaborationRepository();
        foreach (var tenant in new[] { tenantC, nameless, tenantA, tenantB })
            await repository.AddAsync(StudioCollaboration.Invite(tenant, actorId, new PractitionerProfileId(Guid.NewGuid()), CollaborationParty.Practitioner(actorId)), CancellationToken.None);

        var tenants = new FakeTenantRepository();
        tenants.Seed(tenantA, "Альфа");
        tenants.Seed(tenantB, "Бета");
        tenants.Seed(tenantC, "Ґама");

        var result = await BuildClient(repository, tenants).GetOwnCollaborationsAsync(actorId, CancellationToken.None);

        Assert.Equal(["Альфа", "Бета", "Ґама", string.Empty], result.Select(c => c.TenantName));
    }

    [Fact]
    public async Task GetOwnCollaborationsAsync_NoCollaborations_SkipsTenantLookupsEntirely()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenants = new FakeTenantRepository();
        var client = BuildClient(new FakeStudioCollaborationRepository(), tenants);

        var result = await client.GetOwnCollaborationsAsync(actorId, CancellationToken.None);

        Assert.Empty(result);
        Assert.Equal(0, tenants.LookupCount);
    }

    // #2184 — gates the Платіжна система/Підписка settings categories.
    [Fact]
    public async Task IsIndependentAsync_NoActiveCollaboration_ReturnsTrue()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var repository = new FakeStudioCollaborationRepository();
        var invited = StudioCollaboration.Invite(tenantId, actorId, new PractitionerProfileId(Guid.NewGuid()), CollaborationParty.Practitioner(actorId));
        await repository.AddAsync(invited, CancellationToken.None);

        var client = BuildClient(repository, new FakeTenantRepository());

        Assert.True(await client.IsIndependentAsync(actorId, CancellationToken.None));
    }

    [Fact]
    public async Task IsIndependentAsync_HasActiveCollaboration_ReturnsFalse()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var repository = new FakeStudioCollaborationRepository();
        var active = StudioCollaboration.Invite(tenantId, actorId, new PractitionerProfileId(Guid.NewGuid()), CollaborationParty.Practitioner(actorId));
        active.Accept(CollaborationParty.Studio(active.TenantId));
        await repository.AddAsync(active, CancellationToken.None);

        var client = BuildClient(repository, new FakeTenantRepository());

        Assert.False(await client.IsIndependentAsync(actorId, CancellationToken.None));
    }

    [Fact]
    public async Task IsIndependentAsync_NoCollaborationsAtAll_ReturnsTrue()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var client = BuildClient(new FakeStudioCollaborationRepository(), new FakeTenantRepository());

        Assert.True(await client.IsIndependentAsync(actorId, CancellationToken.None));
    }

    // #5496 — the public page (the only caller of GetActiveCollaborationsAsync) renders every row it
    // gets back with no display fold of its own, unlike Sessions; this read-side cap is what stops an
    // unbounded collaboration count from growing "Де викладає" without bound.
    [Fact]
    public async Task GetActiveCollaborationsAsync_CapsAtTwenty()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var repository = new FakeStudioCollaborationRepository();
        for (var i = 0; i < 25; i++)
        {
            var collaboration = StudioCollaboration.Invite(TenantId.New(), actorId, new PractitionerProfileId(Guid.NewGuid()), CollaborationParty.Practitioner(actorId));
            collaboration.Accept(CollaborationParty.Studio(collaboration.TenantId));
            await repository.AddAsync(collaboration, CancellationToken.None);
        }

        var client = BuildClient(repository, new FakeTenantRepository());

        var result = await client.GetActiveCollaborationsAsync(actorId, CancellationToken.None);

        Assert.Equal(20, result.Count);
    }

    [Fact]
    public async Task GetActiveCollaborationsAsync_ExcludesNonActive_RegardlessOfCap()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var repository = new FakeStudioCollaborationRepository();
        var invited = StudioCollaboration.Invite(TenantId.New(), actorId, new PractitionerProfileId(Guid.NewGuid()), CollaborationParty.Practitioner(actorId));
        await repository.AddAsync(invited, CancellationToken.None);
        var active = StudioCollaboration.Invite(TenantId.New(), actorId, new PractitionerProfileId(Guid.NewGuid()), CollaborationParty.Practitioner(actorId));
        active.Accept(CollaborationParty.Studio(active.TenantId));
        await repository.AddAsync(active, CancellationToken.None);

        var client = BuildClient(repository, new FakeTenantRepository());

        var result = await client.GetActiveCollaborationsAsync(actorId, CancellationToken.None);

        var single = Assert.Single(result);
        Assert.Equal(active.Id.Value, single.Id);
    }

    // #2325 — an accepted invite raises a NotificationRequest (Email channel, "actor:<guid>" RecipientRef,
    // the first cross-module notification trigger in this codebase, mirrors PractitionerScheduleClient/
    // #1904's direct-composition pattern). A real RequestNotificationHandler is wired here (not a double —
    // it's a sealed concrete class, and this test file already builds every other handler for real over
    // fake repositories) so the assertions exercise the actual command shape it persists, not a stub.
    [Fact]
    public async Task InviteAsync_RaisesCollaborationInvitedNotification_EmailChannelActorRef()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var profileId = new PractitionerProfileId(Guid.NewGuid());
        var collaborationRepository = new FakeStudioCollaborationRepository();
        var profileRepository = new FakeActivePractitionerProfileRepository(profileId);
        var notifications = new FakeNotificationRepository();
        var client = BuildClient(collaborationRepository, new FakeTenantRepository(), profileRepository, notifications);

        var collaboration = await client.InviteAsync(tenantId, actorId, profileId, CollaborationParty.Studio(tenantId), CancellationToken.None);

        var request = Assert.Single(notifications.Added);
        Assert.Equal(tenantId, request.TenantId);
        Assert.Equal(NotificationChannel.Email, request.Channel);
        Assert.Equal("collaboration.invited", request.TemplateKey);
        Assert.Equal($"actor:{actorId.Value}", request.RecipientRef);
        Assert.Equal(collaboration.Id.ToString(), request.CorrelationKey);
    }

    // The invite itself is the valuable primary action; a notification-request failure (e.g. the
    // Notifications module's own dependencies misbehaving) must never break or roll it back.
    [Fact]
    public async Task InviteAsync_NotificationRequestThrows_InviteStillSucceeds()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var profileId = new PractitionerProfileId(Guid.NewGuid());
        var collaborationRepository = new FakeStudioCollaborationRepository();
        var profileRepository = new FakeActivePractitionerProfileRepository(profileId);
        var notifications = new ThrowingNotificationRepository();
        var client = BuildClient(collaborationRepository, new FakeTenantRepository(), profileRepository, notifications);

        var collaboration = await client.InviteAsync(tenantId, actorId, profileId, CollaborationParty.Studio(tenantId), CancellationToken.None);

        Assert.Equal(CollaborationStatus.Invited.ToString(), collaboration.Status);
        Assert.NotNull(await collaborationRepository.FindAsync(CollaborationId.From(collaboration.Id), CancellationToken.None));
    }

    // ── #7438 / DEC-258 item 5: ending is refused while the teacher leads future classes ──

    private static async Task<(StudioCollaboration Collaboration, FakeStudioCollaborationRepository Repository, TenantId Tenant, PlatformActorId Actor)> ActiveAsync(Guid? target = null)
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var tenant = TenantId.New();
        var repository = new FakeStudioCollaborationRepository();
        var collaboration = StudioCollaboration.Invite(tenant, actor, new PractitionerProfileId(Guid.NewGuid()), CollaborationParty.Studio(tenant), target);
        collaboration.Accept(CollaborationParty.Practitioner(actor));
        await repository.AddAsync(collaboration, CancellationToken.None);
        return (collaboration, repository, tenant, actor);
    }

    private static (IStudioInstructorRepository Roster, IScheduleSlotRepository Slots, StudioInstructor Instructor) Linked(TenantId tenant, PlatformActorId actor, int future)
    {
        var instructor = StudioInstructor.Create(tenant, "Марія Бондар");
        instructor.LinkActor(actor);
        var roster = Substitute.For<IStudioInstructorRepository>();
        roster.GetByLinkedActorIdsAsync(Arg.Any<IReadOnlyList<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<StudioInstructor>>([instructor]));
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.CountFutureForInstructorAsync(tenant, instructor.Id, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(future));
        return (roster, slots, instructor);
    }

    [Fact]
    public async Task EndAsync_RefusedWithTheNumberOfFutureClasses_AndTheCollaborationStaysActive()
    {
        var (collaboration, repository, tenant, actor) = await ActiveAsync();
        var (roster, slots, _) = Linked(tenant, actor, future: 3);
        var client = BuildClient(repository, new FakeTenantRepository(), roster: roster, slots: slots);

        var ex = await Assert.ThrowsAsync<CollaborationEndHasFutureClassesException>(
            () => client.EndAsync(collaboration.Id, "collaboration_end.by_mutual_agreement", CollaborationParty.Studio(tenant), CancellationToken.None));

        Assert.Equal(3, ex.FutureClasses);
        Assert.Equal("studio_collaboration.end_has_future_classes", ex.Message);
        Assert.Equal(CollaborationStatus.Active, collaboration.Status);
    }

    // The number is the space's schedule, so only a PARTY to the collaboration may read it: a caller who is neither gets the same not_a_party the
    // aggregate gives, never futureClasses (a cross-tenant read).
    [Fact]
    public async Task EndAsync_ByANonParty_IsRefusedAsNotAParty_AndTheCountIsNeverComputed()
    {
        var (collaboration, repository, tenant, actor) = await ActiveAsync();
        var (roster, slots, _) = Linked(tenant, actor, future: 3);
        var client = BuildClient(repository, new FakeTenantRepository(), roster: roster, slots: slots);

        var stranger = CollaborationParty.Caller(new PlatformActorId(Guid.NewGuid()), TenantId.New());
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => client.EndAsync(collaboration.Id, "collaboration_end.by_mutual_agreement", stranger, CancellationToken.None));

        Assert.IsNotType<CollaborationEndHasFutureClassesException>(ex);
        Assert.Equal("studio_collaboration.not_a_party", ex.Message);
        await slots.DidNotReceiveWithAnyArgs().CountFutureForInstructorAsync(default!, default, default, default);
    }

    [Fact]
    public async Task EndAsync_SucceedsOnceNoFutureClassIsLeft()
    {
        var (collaboration, repository, tenant, actor) = await ActiveAsync();
        var (roster, slots, _) = Linked(tenant, actor, future: 0);
        var client = BuildClient(repository, new FakeTenantRepository(), roster: roster, slots: slots);

        var ended = await client.EndAsync(collaboration.Id, "collaboration_end.by_mutual_agreement", CollaborationParty.Studio(tenant), CancellationToken.None);

        Assert.Equal(CollaborationStatus.Ended.ToString(), ended.Status);
    }

    [Fact]
    public async Task EndAsync_CountsTheRowTheInvitationTargeted_EvenBeforeAnyActorIsLinked()
    {
        var instructor = StudioInstructor.Create(TenantId.New(), "Ірина Шевчук");
        var (collaboration, repository, tenant, _) = await ActiveAsync(target: instructor.Id.Value);
        var roster = Substitute.For<IStudioInstructorRepository>();
        roster.GetByLinkedActorIdsAsync(Arg.Any<IReadOnlyList<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<StudioInstructor>>([]));
        roster.FindAsync(instructor.Id, collaboration.TenantId, Arg.Any<CancellationToken>()).Returns(Task.FromResult<StudioInstructor?>(instructor));
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.CountFutureForInstructorAsync(collaboration.TenantId, instructor.Id, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(2));
        var client = BuildClient(repository, new FakeTenantRepository(), roster: roster, slots: slots);

        var ex = await Assert.ThrowsAsync<CollaborationEndHasFutureClassesException>(
            () => client.EndAsync(collaboration.Id, "collaboration_end.by_mutual_agreement", CollaborationParty.Studio(tenant), CancellationToken.None));

        Assert.Equal(2, ex.FutureClasses);
    }

    // The client resolves its handlers/repository per-operation from a child scope now (ADR-0014,
    // #3457) — so the test hands it a real container rather than the handlers themselves, and thereby
    // exercises the very resolution path production uses.
    private static CollaborationClient BuildClient(
        FakeStudioCollaborationRepository repository,
        FakeTenantRepository tenants,
        IPractitionerProfileRepository? profiles = null,
        INotificationRepository? notifications = null,
        IStudioInstructorRepository? roster = null,
        IScheduleSlotRepository? slots = null)
    {
        var services = new ServiceCollection();
        services.AddScoped<IStudioCollaborationRepository>(_ => repository);
        services.AddScoped(_ => roster ?? Substitute.For<IStudioInstructorRepository>());
        services.AddScoped(_ => slots ?? Substitute.For<IScheduleSlotRepository>());
        var settings = Substitute.For<IStudioSettingsClient>();
        settings.GetDisciplinesWelcomedAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<string>>([]));
        services.AddSingleton(settings);
        services.AddScoped<ITenantRepository>(_ => tenants);
        services.AddScoped<IPractitionerProfileRepository>(_ => profiles ?? new ThrowingPractitionerProfileRepository());
        services.AddScoped<INotificationRepository>(_ => notifications ?? new FakeNotificationRepository());
        services.AddScoped<INotificationPreferenceRepository>(_ => new FakeNotificationPreferenceRepository());
        services.AddScoped<IPlatformNotificationPreferenceRepository>(_ => new FakePlatformNotificationPreferenceRepository());
        services.AddScoped<IQuietHoursRepository>(_ => new FakeQuietHoursRepository());
        services.AddScoped<IDigestPreferenceRepository>(_ => new FakeDigestPreferenceRepository());
        services.AddScoped<ITenantNotificationDefaultsRepository>(_ => new FakeTenantNotificationDefaultsRepository());
        services.AddScoped<GetCollaborationsByActorHandler>();
        services.AddScoped<GetIsIndependentPractitionerHandler>();
        services.AddScoped<InviteCollaborationHandler>();
        services.AddScoped<AcceptCollaborationHandler>();
        services.AddScoped<DeclineCollaborationHandler>();
        services.AddScoped<WithdrawCollaborationHandler>();
        services.AddScoped<PauseCollaborationHandler>();
        services.AddScoped<ResumeCollaborationHandler>();
        services.AddScoped<EndCollaborationHandler>();
        services.AddScoped<GrantPorukaHandler>();
        services.AddScoped<RequestNotificationHandler>();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ILogger<CollaborationClient>>(NullLogger<CollaborationClient>.Instance);

        var provider = services.BuildServiceProvider();
        return new CollaborationClient(
            provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<ILogger<CollaborationClient>>());
    }

    private sealed class FakeStudioCollaborationRepository : IStudioCollaborationRepository
    {
        private readonly Dictionary<CollaborationId, StudioCollaboration> _store = [];

        public Task<StudioCollaboration?> FindAsync(CollaborationId id, CancellationToken ct)
        {
            _store.TryGetValue(id, out var c);
            return Task.FromResult(c);
        }

        public Task<IReadOnlyList<StudioCollaboration>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<StudioCollaboration>>(
                _store.Values.Where(c => c.TenantId == tenantId).Skip(skip).Take(take).ToList());

        public Task<IReadOnlyList<StudioCollaboration>> GetByActorAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<StudioCollaboration>>(
                _store.Values.Where(c => c.PractitionerActorId == actorId).ToList());

        public Task<IReadOnlyList<StudioCollaboration>> GetPendingRequestsByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudioCollaboration>>([]);

        public Task<IReadOnlyList<StudioCollaboration>> GetLiveByTenantAsync(TenantId tenantId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<StudioCollaboration>>(
                _store.Values
                    .Where(c => c.TenantId == tenantId
                        && c.Status is CollaborationStatus.Active or CollaborationStatus.Paused)
                    .ToList());

        public Task<IReadOnlyList<PractitionerProfileId>> GetActiveProfileIdsByTenantsAsync(
            IReadOnlyList<TenantId> tenantIds, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<PractitionerProfileId>>(
                _store.Values
                    .Where(c => tenantIds.Contains(c.TenantId) && c.Status == CollaborationStatus.Active)
                    .Select(c => c.ProfileId)
                    .Distinct()
                    .ToList());

        public Task AddAsync(StudioCollaboration collaboration, CancellationToken ct)
        {
            _store[collaboration.Id] = collaboration;
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeTenantRepository : ITenantRepository
    {
        private readonly Dictionary<Guid, string> _names = [];
        public int LookupCount { get; private set; }

        public void Seed(TenantId id, string name) => _names[id.Value] = name;

        public Task<Tenant?> FindAsync(TenantId id, CancellationToken ct)
        {
            LookupCount++;
            return Task.FromResult(_names.TryGetValue(id.Value, out var name) ? Tenant.Create(id, name, name.ToLowerInvariant()) : null);
        }

        public Task<Tenant?> FindBySlugAsync(string slug, CancellationToken ct) => throw new NotSupportedException();
        public Task<(IReadOnlyList<Tenant> Items, int TotalCount)> ListActiveAsync(int skip, int take, CancellationToken ct, string? addressLocality = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<Tenant>> ListActiveWithCoordinatesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(Tenant tenant, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class ThrowingPractitionerProfileRepository : IPractitionerProfileRepository
    {
        public Task<PractitionerProfile?> FindAsync(PractitionerProfileId id, CancellationToken ct) => throw new NotSupportedException();
        public Task<PractitionerProfile?> FindByActorAsync(PlatformActorId actorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<PractitionerProfile?> FindBySlugAsync(PractitionerSlug slug, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<PractitionerProfile>> GetByDisciplineAsync(string disciplineName, int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<PractitionerProfile>> SearchAsync(IReadOnlyList<string>? disciplineNames, string? elementCluster, int skip, int take, CancellationToken ct, IReadOnlyList<PractitionerProfileId>? profileIdAllowList = null, string? nameContains = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<PractitionerProfile>> GetByActorIdsAsync(IReadOnlyList<PlatformActorId> actorIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<PublicPractitionerRef>> ListPublicProfilesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(PractitionerProfile profile, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    // #2325 — InviteCollaborationHandler requires an Active profile; FindAsync ignores the id it's
    // asked for and always hands back one already-Active profile (the test doesn't exercise identity
    // matching, only that an invite proceeds and raises its notification).
    private sealed class FakeActivePractitionerProfileRepository : IPractitionerProfileRepository
    {
        private readonly PractitionerProfile _profile;

        public FakeActivePractitionerProfileRepository(PractitionerProfileId id)
        {
            _profile = PractitionerProfile.Create(new PlatformActorId(Guid.NewGuid()), "Test Practitioner");
            _profile.AddDiscipline(new PractitionerDiscipline("Vinyasa", "Yoga", DisciplineElement.Wood));
            _profile.Activate();
        }

        public Task<PractitionerProfile?> FindAsync(PractitionerProfileId id, CancellationToken ct) => Task.FromResult<PractitionerProfile?>(_profile);
        public Task<PractitionerProfile?> FindByActorAsync(PlatformActorId actorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<PractitionerProfile?> FindBySlugAsync(PractitionerSlug slug, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<PractitionerProfile>> GetByDisciplineAsync(string disciplineName, int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<PractitionerProfile>> SearchAsync(IReadOnlyList<string>? disciplineNames, string? elementCluster, int skip, int take, CancellationToken ct, IReadOnlyList<PractitionerProfileId>? profileIdAllowList = null, string? nameContains = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<PractitionerProfile>> GetByActorIdsAsync(IReadOnlyList<PlatformActorId> actorIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<PublicPractitionerRef>> ListPublicProfilesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(PractitionerProfile profile, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeNotificationRepository : INotificationRepository
    {
        public List<NotificationRequest> Added { get; } = [];

        public Task<NotificationRequest?> FindAsync(NotificationId id, TenantId? tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<NotificationRequest>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => Task.FromResult<IReadOnlyList<NotificationRequest>>([]);

        public Task<IReadOnlyList<NotificationRequest>> GetPendingAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<NotificationRequest>> GetDueForDeliveryAsync(NotificationChannel channel, int maxRetryCount, int batchSize, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<NotificationRequest>> GetUnreadAsync(TenantId tenantId, NotificationChannel channel, string templateKey, DateTimeOffset requestedFromUtc, DateTimeOffset requestedToUtc, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<int> GetUnreadCountAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> ExistsForCorrelationAsync(TenantId? tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken ct) => Task.FromResult(false);
        public Task<bool> ExistsAnyStatusForCorrelationAsync(TenantId? tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken ct) => Task.FromResult(false);
        public Task MarkAllReadAsync(TenantId tenantId, DateTimeOffset readAtUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<NotificationRequest>> GetByRecipientRefsAsync(IReadOnlyCollection<string> recipientRefs, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> GetUnreadCountByRecipientRefsAsync(IReadOnlyCollection<string> recipientRefs, CancellationToken ct) => throw new NotSupportedException();
        public Task MarkReadByRecipientRefsAsync(IReadOnlyCollection<string> recipientRefs, DateTimeOffset readAtUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> MarkReadByIdForRecipientRefsAsync(NotificationId id, IReadOnlyCollection<string> recipientRefs, DateTimeOffset readAtUtc, CancellationToken ct) => throw new NotSupportedException();

        public Task<bool> TryAddAsync(NotificationRequest notification, CancellationToken ct)
        {
            Added.Add(notification);
            return Task.FromResult(true);
        }

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class ThrowingNotificationRepository : INotificationRepository
    {
        public Task<NotificationRequest?> FindAsync(NotificationId id, TenantId? tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<NotificationRequest>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => Task.FromResult<IReadOnlyList<NotificationRequest>>([]);

        public Task<IReadOnlyList<NotificationRequest>> GetPendingAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<NotificationRequest>> GetDueForDeliveryAsync(NotificationChannel channel, int maxRetryCount, int batchSize, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<NotificationRequest>> GetUnreadAsync(TenantId tenantId, NotificationChannel channel, string templateKey, DateTimeOffset requestedFromUtc, DateTimeOffset requestedToUtc, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<int> GetUnreadCountAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> ExistsForCorrelationAsync(TenantId? tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken ct) => throw new InvalidOperationException("Simulated Notifications module outage.");
        public Task<bool> ExistsAnyStatusForCorrelationAsync(TenantId? tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken ct) => throw new InvalidOperationException("Simulated Notifications module outage.");
        public Task MarkAllReadAsync(TenantId tenantId, DateTimeOffset readAtUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<NotificationRequest>> GetByRecipientRefsAsync(IReadOnlyCollection<string> recipientRefs, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> GetUnreadCountByRecipientRefsAsync(IReadOnlyCollection<string> recipientRefs, CancellationToken ct) => throw new NotSupportedException();
        public Task MarkReadByRecipientRefsAsync(IReadOnlyCollection<string> recipientRefs, DateTimeOffset readAtUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> MarkReadByIdForRecipientRefsAsync(NotificationId id, IReadOnlyCollection<string> recipientRefs, DateTimeOffset readAtUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> TryAddAsync(NotificationRequest notification, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeNotificationPreferenceRepository : INotificationPreferenceRepository
    {
        public Task<NotificationPreference?> FindAsync(TenantId tenantId, string recipientId, string notificationType, NotificationChannel channel, CancellationToken ct) => Task.FromResult<NotificationPreference?>(null);
        public Task<IReadOnlyList<NotificationPreference>> GetByRecipientAsync(TenantId tenantId, string recipientId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<NotificationPreference>> GetByRecipientAcrossTenantsAsync(string recipientId, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(NotificationPreference preference, CancellationToken ct) => throw new NotSupportedException();
        public Task RemoveRangeAsync(IReadOnlyList<NotificationPreference> preferences, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    // The invitee has switched e-mail on (DEC-336), so the invite goes out (#2678). What matters is
    // that this repository is now CONSULTED at all: the invitee is a practitioner, addressed `actor:`, and
    // before this there was no keyspace their preference could live in.
    private sealed class FakePlatformNotificationPreferenceRepository : IPlatformNotificationPreferenceRepository
    {
        public Task<PlatformNotificationPreference?> FindAsync(PlatformActorId actorId, string notificationType, NotificationChannel channel, CancellationToken ct) =>
            Task.FromResult<PlatformNotificationPreference?>(PlatformNotificationPreference.Create(actorId, notificationType, channel, isEnabled: true, isMandatory: false));   // DEC-336: the invite goes by e-mail only once switched on
        public Task<IReadOnlyList<PlatformNotificationPreference>> GetByActorAsync(PlatformActorId actorId, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(PlatformNotificationPreference preference, CancellationToken ct) => throw new NotSupportedException();
        public Task RemoveRangeAsync(IReadOnlyList<PlatformNotificationPreference> preferences, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeQuietHoursRepository : IQuietHoursRepository
    {
        public Task<PlatformQuietHours?> FindAsync(PlatformActorId actorId, CancellationToken ct) => Task.FromResult<PlatformQuietHours?>(null);
        public Task AddAsync(PlatformQuietHours quietHours, CancellationToken ct) => throw new NotSupportedException();
        public Task RemoveAsync(PlatformQuietHours quietHours, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeDigestPreferenceRepository : IDigestPreferenceRepository
    {
        public Task<PlatformDigestPreference?> FindAsync(PlatformActorId actorId, CancellationToken ct) => Task.FromResult<PlatformDigestPreference?>(null);
        public Task AddAsync(PlatformDigestPreference preference, CancellationToken ct) => throw new NotSupportedException();
        public Task RemoveAsync(PlatformDigestPreference preference, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeTenantNotificationDefaultsRepository : ITenantNotificationDefaultsRepository
    {
        public Task<TenantNotificationDefaults?> FindAsync(TenantId tenantId, CancellationToken ct) => Task.FromResult<TenantNotificationDefaults?>(null);
        public Task AddAsync(TenantNotificationDefaults defaults, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }
}
