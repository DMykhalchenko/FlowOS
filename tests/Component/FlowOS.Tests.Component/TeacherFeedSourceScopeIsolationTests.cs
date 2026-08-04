using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Feed;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #3574 — TeacherFeedSource used to constructor-inject GetTeacherFeedHandler + ITenantRepository +
// IHallRepository, binding it to the circuit's single Scoped DbContext. The teacher's «Розклад» group
// then raced the rest of /me/feed on that one context, live on a dev server against clean main:
// «A second operation was started on this context instance» out of
// StudioInstructorRepository.GetByLinkedActorIdsAsync — and SafeLoadAsync degraded the cell to empty,
// so the reader saw a calm, wrong «no upcoming classes» rather than an error.
//
// These tests OVERLAP two loads on purpose. Awaiting them one after the other could not fail before the
// fix or after it — a guard that cannot fail reads exactly like a guard that passes (#3386). The
// architecture guard next to this one reads constructor SHAPE and is blind to the race itself.
//
// The stand-in for EF's ConcurrencyDetector is ConcurrencyDetectingInstructorRepository: it throws if a
// second operation starts on the SAME instance while one is in flight — same rule, same message shape,
// and the same repository method the live stack trace names.
public sealed class TeacherFeedSourceScopeIsolationTests
{
    [Fact]
    public async Task ConcurrentLoads_EachGetTheirOwnScope_SoTheSharedRepositoryIsNeverUsedTwiceAtOnce()
    {
        var probe = new ConcurrencyProbe(expectedParticipants: 2);
        var sut = Build(probe, ServiceLifetime.Scoped, out var provider);
        using var _ = provider;

        // Both loads are in flight together: the repository blocks until BOTH have entered, so if they
        // shared one instance the detector would fire. It cannot pass by accident of timing.
        var first = sut.GetAsync(PlatformActorId.New(), From, To);
        var second = sut.GetAsync(PlatformActorId.New(), From, To);

        await Task.WhenAll(first, second);

        Assert.Equal(2, probe.InstancesCreated);
        Assert.Equal(0, probe.ConcurrentUseDetected);
    }

    // The control. Without it the test above would pass for any reason at all — including a detector that
    // can never fire. Registering the same repository as a Singleton reproduces the pre-fix shape (one
    // instance shared across both loads) and the detector MUST catch it.
    [Fact]
    public async Task Control_WhenTheRepositoryIsSharedAcrossBothLoads_TheDetectorFires()
    {
        var probe = new ConcurrencyProbe(expectedParticipants: 2);
        var sut = Build(probe, ServiceLifetime.Singleton, out var provider);
        using var _ = provider;

        var first = sut.GetAsync(PlatformActorId.New(), From, To);
        var second = sut.GetAsync(PlatformActorId.New(), From, To);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Task.WhenAll(first, second));

        Assert.Equal(1, probe.InstancesCreated);
        Assert.True(probe.ConcurrentUseDetected > 0);
    }

    private static readonly DateTimeOffset From = DateTimeOffset.UtcNow;
    private static readonly DateTimeOffset To = DateTimeOffset.UtcNow.AddDays(7);

    private static TeacherFeedSource Build(
        ConcurrencyProbe probe, ServiceLifetime repositoryLifetime, out ServiceProvider provider)
    {
        var services = new ServiceCollection();
        if (repositoryLifetime == ServiceLifetime.Singleton)
            services.AddSingleton<IStudioInstructorRepository>(_ => new ConcurrencyDetectingInstructorRepository(probe));
        else
            services.AddScoped<IStudioInstructorRepository>(_ => new ConcurrencyDetectingInstructorRepository(probe));

        services.AddScoped(_ => Substitute.For<IScheduleSlotRepository>());
        services.AddScoped(_ => Substitute.For<ITenantRepository>());
        services.AddScoped(_ => Substitute.For<IHallRepository>());
        services.AddScoped<GetTeacherFeedHandler>();
        provider = services.BuildServiceProvider();
        return new TeacherFeedSource(provider.GetRequiredService<IServiceScopeFactory>());
    }

    private sealed class ConcurrencyProbe(int expectedParticipants)
    {
        private readonly TaskCompletionSource _allArrived =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrived;

        public int InstancesCreated;
        public int ConcurrentUseDetected;

        // Holds each caller until every expected participant has entered, so the loads genuinely overlap
        // rather than merely being started together.
        public async Task RendezvousAsync()
        {
            if (Interlocked.Increment(ref _arrived) >= expectedParticipants)
                _allArrived.TrySetResult();

            await _allArrived.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }

        // In the control case the second caller is rejected before it ever arrives, so the first would wait
        // for a participant that is never coming. Releasing on detection keeps that test's failure the one
        // it is about — the concurrency violation — instead of a timeout that merely looks like one.
        public void ReleaseAll() => _allArrived.TrySetResult();
    }

    private sealed class ConcurrencyDetectingInstructorRepository : IStudioInstructorRepository
    {
        private readonly ConcurrencyProbe _probe;
        private int _inFlight;

        public ConcurrencyDetectingInstructorRepository(ConcurrencyProbe probe)
        {
            _probe = probe;
            Interlocked.Increment(ref probe.InstancesCreated);
        }

        public async Task<IReadOnlyList<StudioInstructor>> GetByLinkedActorIdsAsync(
            IReadOnlyList<PlatformActorId> actorIds, CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _inFlight) > 1)
            {
                Interlocked.Increment(ref _probe.ConcurrentUseDetected);
                Interlocked.Decrement(ref _inFlight);
                _probe.ReleaseAll();
                throw new InvalidOperationException(
                    "A second operation was started on this context instance before a previous operation completed.");
            }

            try
            {
                await _probe.RendezvousAsync();
                return [];
            }
            finally
            {
                Interlocked.Decrement(ref _inFlight);
            }
        }

        public Task<StudioInstructor?> FindAsync(StudioInstructorId id, TenantId tenantId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructor>> GetByTenantAsync(TenantId tenantId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructor>> GetByIdsAsync(IReadOnlyList<StudioInstructorId> ids, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task AddAsync(StudioInstructor instructor, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
