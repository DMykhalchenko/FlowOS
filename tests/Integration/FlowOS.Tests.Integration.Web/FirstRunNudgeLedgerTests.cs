using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

public sealed class FirstRunNudgeLedgerTests
{
    [Fact]
    public void Settled_IsPerPersonAndFacet_NeverShared()
    {
        using var ledger = new FirstRunNudgeLedger();
        var person = Guid.NewGuid();

        ledger.Settle(person, AppFacet.Host);

        Assert.True(ledger.IsSettled(person, AppFacet.Host));
        Assert.False(ledger.IsSettled(person, AppFacet.Student));
        Assert.False(ledger.IsSettled(Guid.NewGuid(), AppFacet.Host));
    }

    [Fact]
    public async Task EnsureAsync_RequestsTheNudgesOncePerPersonAndFacet_NotOnEveryPageLoad()
    {
        using var ledger = new FirstRunNudgeLedger();
        var notifications = Substitute.For<INotificationRepository>();
        using var provider = Provider(notifications);
        var service = new FirstRunNudgeService(provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<FirstRunNudgeService>.Instance, ledger);
        var person = Guid.NewGuid();

        await service.EnsureAsync(person, AppFacet.Host);
        var afterFirst = notifications.ReceivedCalls().Count();
        await service.EnsureAsync(person, AppFacet.Host);
        await service.EnsureAsync(person, AppFacet.Host);
        var afterRepeats = notifications.ReceivedCalls().Count();
        await service.EnsureAsync(Guid.NewGuid(), AppFacet.Host);
        var afterAnotherPerson = notifications.ReceivedCalls().Count();

        Assert.True(afterFirst > 0, "the first load must attempt the nudges");
        Assert.Equal(afterFirst, afterRepeats);
        Assert.True(afterAnotherPerson > afterRepeats, "another person was skipped because someone else's nudges were settled");
    }

    [Fact]
    public async Task EnsureAsync_KeepsRetrying_WhenTheNudgesCouldNotBeSettled()
    {
        using var ledger = new FirstRunNudgeLedger();
        var scopes = Substitute.For<IServiceScopeFactory>();
        scopes.CreateScope().Returns(_ => throw new InvalidOperationException("scope unavailable"));
        var service = new FirstRunNudgeService(scopes, NullLogger<FirstRunNudgeService>.Instance, ledger);
        var person = Guid.NewGuid();

        await service.EnsureAsync(person, AppFacet.Student);
        await service.EnsureAsync(person, AppFacet.Student);

        Assert.False(ledger.IsSettled(person, AppFacet.Student));
        Assert.Equal(2, scopes.ReceivedCalls().Count());
    }

    private static ServiceProvider Provider(INotificationRepository notifications)
    {
        var services = new ServiceCollection();
        services.AddSingleton(notifications);
        services.AddSingleton(Substitute.For<INotificationPreferenceRepository>());
        services.AddSingleton(Substitute.For<IPlatformNotificationPreferenceRepository>());
        services.AddSingleton(Substitute.For<IQuietHoursRepository>());
        services.AddSingleton(Substitute.For<IDigestPreferenceRepository>());
        services.AddSingleton(Substitute.For<ITenantNotificationDefaultsRepository>());
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<RequestNotificationHandler>();
        return services.BuildServiceProvider();
    }
}
