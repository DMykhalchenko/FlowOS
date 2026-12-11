using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Web.Feed;
using FlowOS.Web.Profile;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #3586 — the last three feed sources on the ADR-0014 rollout (DiscoveryFeedSource, HostFeedSource,
// NewStudentsFeedSource) used to constructor-inject their Application handlers and repositories, binding
// each to the circuit's single Scoped DbContext. All three are constructor-injected into
// DefaultActiveFeedStore, which fans out the /me/feed ring — the shape that produced #3396 (31
// «A second operation was started on this context instance» in five minutes on staging).
//
// Each pair below OVERLAPS two loads on purpose: the shared repository blocks until BOTH have entered,
// so a sequential await could not distinguish the fixed code from the broken code. The architecture
// guard beside this file reads constructor SHAPE and is structurally blind to the race itself.
//
// Every case carries its CONTROL — the same source built with the repository registered Singleton, which
// reproduces the pre-fix shape (one instance shared by both loads). Without it, a green result here would
// pass for any reason at all, including a detector that can never fire (#3386, and the mirror half of the
// evidence rule: a positive result needs a negative case that must come back red).
public sealed class FeedSourceScopeIsolationTests
{
    [Fact]
    public async Task HostFeedSource_ConcurrentLoads_EachGetTheirOwnScope()
    {
        var probe = new ScopeIsolationProbe();
        using var provider = BuildHost(probe, ServiceLifetime.Scoped);
        var sut = new HostFeedSource(provider.GetRequiredService<IServiceScopeFactory>());

        await Task.WhenAll(
            sut.GetAsync(TenantId.New(), From, To),
            sut.GetAsync(TenantId.New(), From, To));

        Assert.Equal(2, probe.InstancesCreated);
        Assert.Equal(0, probe.ConcurrentUseDetected);
    }

    [Fact]
    public async Task Control_HostFeedSource_WhenTheRepositoryIsShared_TheDetectorFires()
    {
        var probe = new ScopeIsolationProbe();
        using var provider = BuildHost(probe, ServiceLifetime.Singleton);
        var sut = new HostFeedSource(provider.GetRequiredService<IServiceScopeFactory>());

        await Assert.ThrowsAsync<InvalidOperationException>(() => Task.WhenAll(
            sut.GetAsync(TenantId.New(), From, To),
            sut.GetAsync(TenantId.New(), From, To)));

        Assert.Equal(1, probe.InstancesCreated);
        Assert.True(probe.ConcurrentUseDetected > 0);
    }

    [Fact]
    public async Task DiscoveryFeedSource_ConcurrentLoads_EachGetTheirOwnScope()
    {
        var probe = new ScopeIsolationProbe();
        using var provider = BuildDiscovery(probe, ServiceLifetime.Scoped);
        var sut = new DiscoveryFeedSource(
            Substitute.For<IPersonAvatarClient>(),
            provider.GetRequiredService<IServiceScopeFactory>());

        await Task.WhenAll(
            sut.GetAsync(From, To, CancellationToken.None),
            sut.GetAsync(From, To, CancellationToken.None));

        Assert.Equal(2, probe.InstancesCreated);
        Assert.Equal(0, probe.ConcurrentUseDetected);
    }

    [Fact]
    public async Task Control_DiscoveryFeedSource_WhenTheRepositoryIsShared_TheDetectorFires()
    {
        var probe = new ScopeIsolationProbe();
        using var provider = BuildDiscovery(probe, ServiceLifetime.Singleton);
        var sut = new DiscoveryFeedSource(
            Substitute.For<IPersonAvatarClient>(),
            provider.GetRequiredService<IServiceScopeFactory>());

        await Assert.ThrowsAsync<InvalidOperationException>(() => Task.WhenAll(
            sut.GetAsync(From, To, CancellationToken.None),
            sut.GetAsync(From, To, CancellationToken.None)));

        Assert.Equal(1, probe.InstancesCreated);
        Assert.True(probe.ConcurrentUseDetected > 0);
    }

    [Fact]
    public async Task NewStudentsFeedSource_ConcurrentLoads_EachGetTheirOwnScope()
    {
        var probe = new ScopeIsolationProbe();
        using var provider = BuildNewStudents(probe, ServiceLifetime.Scoped);
        var sut = NewStudents(provider);

        await Task.WhenAll(
            sut.GetAsync(PlatformActorId.New(), CancellationToken.None),
            sut.GetAsync(PlatformActorId.New(), CancellationToken.None));

        Assert.Equal(2, probe.InstancesCreated);
        Assert.Equal(0, probe.ConcurrentUseDetected);
    }

    [Fact]
    public async Task Control_NewStudentsFeedSource_WhenTheRepositoryIsShared_TheDetectorFires()
    {
        var probe = new ScopeIsolationProbe();
        using var provider = BuildNewStudents(probe, ServiceLifetime.Singleton);
        var sut = NewStudents(provider);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Task.WhenAll(
            sut.GetAsync(PlatformActorId.New(), CancellationToken.None),
            sut.GetAsync(PlatformActorId.New(), CancellationToken.None)));

        Assert.Equal(1, probe.InstancesCreated);
        Assert.True(probe.ConcurrentUseDetected > 0);
    }

    private static readonly DateTimeOffset From = DateTimeOffset.UtcNow;
    private static readonly DateTimeOffset To = DateTimeOffset.UtcNow.AddDays(7);

    private static NewStudentsFeedSource NewStudents(ServiceProvider provider) =>
        new(
            Substitute.For<IPersonAvatarClient>(),
            Substitute.For<IDisciplineTaxonomyReader>(),
            provider.GetRequiredService<IServiceScopeFactory>(),
            new KeyEchoLocalizer());

    // PublicResource is internal, so NSubstitute cannot proxy IStringLocalizer<PublicResource>.
    private sealed class KeyEchoLocalizer : Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.PublicResource>
    {
        public Microsoft.Extensions.Localization.LocalizedString this[string name] => new(name, name);
        public Microsoft.Extensions.Localization.LocalizedString this[string name, params object[] arguments] => new(name, name);
        public IEnumerable<Microsoft.Extensions.Localization.LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }

    private static ServiceProvider BuildHost(ScopeIsolationProbe probe, ServiceLifetime lifetime)
    {
        var services = new ServiceCollection();
        services.AddWithLifetime<IScheduleSlotRepository>(lifetime, () => HostSlotRepository(probe));
        services.AddScoped(_ => Substitute.For<IStudioInstructorRepository>());
        services.AddScoped(_ => Substitute.For<ITenantRepository>());
        services.AddScoped(_ => Substitute.For<IHallRepository>());
        services.AddScoped(_ => Substitute.For<IPersonAvatarClient>());
        services.AddScoped(_ => Substitute.For<IDisciplineTaxonomyReader>());
        services.AddScoped<GetHostFeedHandler>();
        return services.BuildServiceProvider();
    }

    private static ServiceProvider BuildDiscovery(ScopeIsolationProbe probe, ServiceLifetime lifetime)
    {
        var services = new ServiceCollection();
        services.AddWithLifetime<IScheduleSlotRepository>(lifetime, () => PublicSlotRepository(probe));
        services.AddScoped(_ => Substitute.For<IStudioInstructorRepository>());
        services.AddScoped(_ => Substitute.For<ITenantRepository>());
        services.AddScoped(_ => Substitute.For<IHallRepository>());
        services.AddScoped(_ => Substitute.For<IPractitionerProfileRepository>());
        services.AddScoped(_ => Substitute.For<IStudioCollaborationRepository>());
        services.AddScoped(_ => Substitute.For<IDisciplineTaxonomyReader>());
        services.AddScoped<GetPublicOpenSlotsHandler>();
        services.AddScoped<FlowOS.Modules.Scheduling.Application.Hiding.ISchedulingHiddenActors, AllVisibleSchedulingHiddenActors>();
        services.AddScoped<GetOwnPractitionerProfileHandler>();
        services.AddScoped<GetCollaborationsByActorHandler>();
        return services.BuildServiceProvider();
    }

    private static ServiceProvider BuildNewStudents(ScopeIsolationProbe probe, ServiceLifetime lifetime)
    {
        var services = new ServiceCollection();
        services.AddWithLifetime<IEdgeRepository>(lifetime, () => EdgeRepository(probe));
        services.AddScoped(_ => Substitute.For<IPractitionerProfileRepository>());
        services.AddScoped<GetNewStudentsForTeacherHandler>();
        services.AddScoped<GetOwnPractitionerProfileHandler>();
        return services.BuildServiceProvider();
    }

    // The stand-in for EF's ConcurrencyDetector, on the repository the live #3396 stack traces name: it
    // throws if a second operation starts on the SAME instance while one is in flight — same rule, same
    // message shape. Each returns an EMPTY list, so the source short-circuits and the test measures the
    // shared-instance question and nothing else.
    private static IScheduleSlotRepository HostSlotRepository(ScopeIsolationProbe probe)
    {
        var repository = Substitute.For<IScheduleSlotRepository>();
        var gate = new ConcurrencyGate(probe);
        // The host feed reads the paused-inclusive window (#8134, always on since #10828 layer 7c).
        repository.GetInWindowAsync(default, default, default, default)
            .ReturnsForAnyArgs(_ => gate.EnterAsync<ScheduleSlot>());
        return repository;
    }

    private static IScheduleSlotRepository PublicSlotRepository(ScopeIsolationProbe probe)
    {
        var repository = Substitute.For<IScheduleSlotRepository>();
        var gate = new ConcurrencyGate(probe);
        repository.GetAllBookingOpenByDateRangeAsync(default, default, default)
            .ReturnsForAnyArgs(_ => gate.EnterAsync<ScheduleSlot>());
        return repository;
    }

    private static IEdgeRepository EdgeRepository(ScopeIsolationProbe probe)
    {
        var repository = Substitute.For<IEdgeRepository>();
        var gate = new ConcurrencyGate(probe);
        repository.GetRecentStudentsForTeacherAsync(default, default, default)
            .ReturnsForAnyArgs(_ => gate.EnterAsync<RecentStudentEdge>());
        return repository;
    }
}
