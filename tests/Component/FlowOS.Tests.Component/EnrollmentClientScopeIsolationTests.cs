using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Web.LearningPaths;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #5242 — same shape as ScheduleAdminClientScopeIsolationTests: two overlapped calls, with a Singleton
// control proving the detector can fire (a guard that cannot fail reads exactly like one that passes).
public sealed class EnrollmentClientScopeIsolationTests
{
    [Fact]
    public async Task ConcurrentCalls_EachGetTheirOwnScope_SoTheSharedDependencyIsNeverUsedTwiceAtOnce()
    {
        var probe = new ScopeIsolationProbe();
        var sut = Build(probe, ServiceLifetime.Scoped, out var provider);
        using var _ = provider;

        var first = sut.GetStudentEnrollmentsAsync(TenantId.New(), Guid.NewGuid(), CancellationToken.None);
        var second = sut.GetStudentEnrollmentsAsync(TenantId.New(), Guid.NewGuid(), CancellationToken.None);

        await Task.WhenAll(first, second);

        Assert.Equal(2, probe.InstancesCreated);
        Assert.Equal(0, probe.ConcurrentUseDetected);
    }

    [Fact]
    public async Task Control_WhenTheDependencyIsSharedAcrossBothCalls_TheDetectorFires()
    {
        var probe = new ScopeIsolationProbe();
        var sut = Build(probe, ServiceLifetime.Singleton, out var provider);
        using var _ = provider;

        var first = sut.GetStudentEnrollmentsAsync(TenantId.New(), Guid.NewGuid(), CancellationToken.None);
        var second = sut.GetStudentEnrollmentsAsync(TenantId.New(), Guid.NewGuid(), CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Task.WhenAll(first, second));

        Assert.Equal(1, probe.InstancesCreated);
        Assert.True(probe.ConcurrentUseDetected > 0);
    }

    private static EnrollmentClient Build(
        ScopeIsolationProbe probe, ServiceLifetime repositoryLifetime, out ServiceProvider provider)
    {
        var services = new ServiceCollection();
        services.AddWithLifetime<IEnrollmentRepository>(repositoryLifetime, () => Repository(probe));
        services.AddScoped<GetStudentEnrollmentsQueryHandler>();
        provider = services.BuildServiceProvider();
        return new EnrollmentClient(provider.GetRequiredService<IServiceScopeFactory>());
    }

    private static IEnrollmentRepository Repository(ScopeIsolationProbe probe)
    {
        var repository = Substitute.For<IEnrollmentRepository>();
        var gate = new ConcurrencyGate(probe);
        repository.GetBySubjectAsync(default, default, default)
            .ReturnsForAnyArgs(_ => gate.EnterAsync<Enrollment>());
        return repository;
    }
}
