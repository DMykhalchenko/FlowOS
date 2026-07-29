using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #3396 — ScheduleAdminClient used to constructor-inject ten handlers plus IBookingRepository, binding it
// to the circuit's single Scoped DbContext. Two components querying at once then raced on it, which on
// staging produced 31 «A second operation was started on this context instance» in five minutes.
//
// These tests OVERLAP two calls on purpose. A test that awaited them one after the other could not fail
// before the fix or after it, which is the whole failure mode this epic (#3386) exists to stop: a guard
// that cannot fail reads exactly like a guard that passes.
//
// The stand-in for EF's ConcurrencyDetector is ConcurrencyDetectingSlotRepository: it throws if a second
// operation starts on the SAME instance while one is in flight — the same rule, same message shape.
public sealed class ScheduleAdminClientScopeIsolationTests
{
    [Fact]
    public async Task ConcurrentCalls_EachGetTheirOwnScope_SoTheSharedDependencyIsNeverUsedTwiceAtOnce()
    {
        var probe = new ConcurrencyProbe(expectedParticipants: 2);
        var sut = Build(probe, ServiceLifetime.Scoped, out var provider);
        using var _ = provider;

        // Both calls are in flight together: the repository blocks until BOTH have entered, so if they
        // shared one instance the detector would fire. It cannot pass by accident of timing.
        var first = sut.GetSlotsInWindowAsync(TenantId.New(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(7), CancellationToken.None);
        var second = sut.GetSlotsInWindowAsync(TenantId.New(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(7), CancellationToken.None);

        await Task.WhenAll(first, second);

        Assert.Equal(2, probe.InstancesCreated);
        Assert.Equal(0, probe.ConcurrentUseDetected);
    }

    // The control. Without it, the test above would pass for any reason at all — including a detector that
    // can never fire. Registering the same repository as a Singleton reproduces the pre-fix shape (one
    // instance shared across both operations) and the detector MUST catch it.
    [Fact]
    public async Task Control_WhenTheDependencyIsSharedAcrossBothCalls_TheDetectorFires()
    {
        var probe = new ConcurrencyProbe(expectedParticipants: 2);
        var sut = Build(probe, ServiceLifetime.Singleton, out var provider);
        using var _ = provider;

        var first = sut.GetSlotsInWindowAsync(TenantId.New(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(7), CancellationToken.None);
        var second = sut.GetSlotsInWindowAsync(TenantId.New(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(7), CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Task.WhenAll(first, second));

        Assert.Equal(1, probe.InstancesCreated);
        Assert.True(probe.ConcurrentUseDetected > 0);
    }

    private static ScheduleAdminClient Build(
        ConcurrencyProbe probe, ServiceLifetime repositoryLifetime, out ServiceProvider provider)
    {
        var services = new ServiceCollection();
        if (repositoryLifetime == ServiceLifetime.Singleton)
            services.AddSingleton<IScheduleSlotRepository>(_ => new ConcurrencyDetectingSlotRepository(probe));
        else
            services.AddScoped<IScheduleSlotRepository>(_ => new ConcurrencyDetectingSlotRepository(probe));

        services.AddScoped<GetTenantSlotsInWindowQueryHandler>();
        provider = services.BuildServiceProvider();
        return new ScheduleAdminClient(provider.GetRequiredService<IServiceScopeFactory>());
    }

    private sealed class ConcurrencyProbe(int expectedParticipants)
    {
        private readonly TaskCompletionSource _allArrived =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrived;

        public int InstancesCreated;
        public int ConcurrentUseDetected;

        // Holds each caller until every expected participant has entered, so the operations genuinely
        // overlap rather than merely being started together.
        public async Task RendezvousAsync()
        {
            if (Interlocked.Increment(ref _arrived) >= expectedParticipants)
                _allArrived.TrySetResult();

            await _allArrived.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }

        // In the control case the second caller is rejected before it ever arrives, so the first would
        // wait for a participant that is never coming. Releasing on detection keeps that test's failure
        // the one it is about — the concurrency violation — instead of a timeout that merely looks like one.
        public void ReleaseAll() => _allArrived.TrySetResult();
    }

    private sealed class ConcurrencyDetectingSlotRepository : IScheduleSlotRepository
    {
        private readonly ConcurrencyProbe _probe;
        private int _inFlight;

        public ConcurrencyDetectingSlotRepository(ConcurrencyProbe probe)
        {
            _probe = probe;
            Interlocked.Increment(ref probe.InstancesCreated);
        }

        public async Task<IReadOnlyList<ScheduleSlot>> GetInWindowAsync(
            TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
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

        public Task<ScheduleSlot?> FindAsync(ScheduleSlotId id, TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleSlot?> FindByIdAsync(ScheduleSlotId id, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetByIdsAsync(TenantId tenantId, IReadOnlyCollection<ScheduleSlotId> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountByTenantAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByDateRangeAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByTenantIdsAndDateRangeAsync(IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByInstructorIdsAsync(IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetByInstructorIdsAndDateRangeAsync(IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetAllBookingOpenByDateRangeAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetActiveByTenantAndDateRangeAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetOverlappingAsync(TenantId tenantId, DateTimeOffset startUtc, DateTimeOffset endUtc, HallId hallId, StudioInstructorId? instructorId, ScheduleSlotId? excludeSlotId, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(ScheduleSlot slot, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }
}
