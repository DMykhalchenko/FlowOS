using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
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
// The stand-in for EF's ConcurrencyDetector is the shared ConcurrencyGate (ScopeIsolationProbe.cs): it
// throws if a second operation starts on the SAME instance while one is in flight — same rule, same
// message shape.
public sealed class ScheduleAdminClientScopeIsolationTests
{
    [Fact]
    public async Task ConcurrentCalls_EachGetTheirOwnScope_SoTheSharedDependencyIsNeverUsedTwiceAtOnce()
    {
        var probe = new ScopeIsolationProbe();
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
        var probe = new ScopeIsolationProbe();
        var sut = Build(probe, ServiceLifetime.Singleton, out var provider);
        using var _ = provider;

        var first = sut.GetSlotsInWindowAsync(TenantId.New(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(7), CancellationToken.None);
        var second = sut.GetSlotsInWindowAsync(TenantId.New(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(7), CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Task.WhenAll(first, second));

        Assert.Equal(1, probe.InstancesCreated);
        Assert.True(probe.ConcurrentUseDetected > 0);
    }

    private static ScheduleAdminClient Build(
        ScopeIsolationProbe probe, ServiceLifetime repositoryLifetime, out ServiceProvider provider)
    {
        var services = new ServiceCollection();
        services.AddWithLifetime<IScheduleSlotRepository>(repositoryLifetime, () => SlotRepository(probe));
        services.AddSingleton(Substitute.For<IStudioInstructorRepository>());

        services.AddScoped<GetTenantSlotsInWindowQueryHandler>();
        provider = services.BuildServiceProvider();
        return new ScheduleAdminClient(provider.GetRequiredService<IServiceScopeFactory>());
    }

    private static IScheduleSlotRepository SlotRepository(ScopeIsolationProbe probe)
    {
        var repository = Substitute.For<IScheduleSlotRepository>();
        var gate = new ConcurrencyGate(probe);
        repository.GetInWindowAsync(default, default, default, default)
            .ReturnsForAnyArgs(_ => gate.EnterAsync<ScheduleSlot>());
        return repository;
    }
}
