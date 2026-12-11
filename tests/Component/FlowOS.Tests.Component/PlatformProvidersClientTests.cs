// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Application.PlatformAdmin;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Notifications.Application.PlatformAdmin;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.PlatformAdmin;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Application.PlatformAdmin.Connections;
using FlowOS.Modules.Platform.Application.SignInProviders;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.SignInProviders;
using FlowOS.Web.Platform;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-321 (#7585 layer 3) — the table of providers, read through the real handlers over substituted stores: each row from its own module,
// one module's outage leaving only its row «unknown», the 24-hour window, and the key date from configuration.
public sealed class PlatformProvidersClientTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);
    private static readonly OperatorContext Operator = new(PlatformActorId.From(Guid.Parse("8d1c4f0a-2b6e-4c3d-9e7f-1a2b3c4d5e6f")));

    private readonly IPlatformAdminPaymentActivityRepository _payments = Substitute.For<IPlatformAdminPaymentActivityRepository>();
    private readonly IPlatformAdminNotificationRepository _notifications = Substitute.For<IPlatformAdminNotificationRepository>();
    private readonly IPlatformAdminIntegrationRepository _integrations = Substitute.For<IPlatformAdminIntegrationRepository>();
    private readonly IPlatformAdminSmsRepository _sms = Substitute.For<IPlatformAdminSmsRepository>();
    private readonly IPlatformAdminSignInProviderRepository _spaces = Substitute.For<IPlatformAdminSignInProviderRepository>();
    private readonly ISignInProviderVerificationStore _verifications = Substitute.For<ISignInProviderVerificationStore>();
    private readonly IOperatorAuditRepository _audit = Substitute.For<IOperatorAuditRepository>();
    private readonly ISmsBalanceReader _balance = Substitute.For<ISmsBalanceReader>();
    private readonly IProviderConnectionProbe _telegramProbe = Substitute.For<IProviderConnectionProbe>();

    public PlatformProvidersClientTests()
    {
        _payments.GetActivityAsync(PaymentProvider.Monobank, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(new ProviderActivity(Now.AddMinutes(-2), 0));
        _payments.GetActivityAsync(PaymentProvider.LiqPay, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(new ProviderActivity(Now.AddMinutes(-14), 1));
        _notifications.GetChannelActivityAsync(NotificationChannel.Telegram, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(new ProviderActivity(Now.AddMinutes(-1), 2));
        _integrations.GetProviderActivityAsync(ExternalProvider.Google, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(new ProviderActivity(null, 0));
        _sms.LastIssuedAtAsync(Arg.Any<CancellationToken>()).Returns(Now.AddSeconds(-20));
        _verifications.VerifiedAsync(Arg.Any<CancellationToken>())
            .Returns(new HashSet<SignInProviderKind> { SignInProviderKind.Google, SignInProviderKind.Telegram });
        _spaces.CountActiveSpacesEnabledAsync(SignInProviderKind.Facebook, Arg.Any<CancellationToken>()).Returns(3);
        _spaces.CountActiveSpacesEnabledAsync(SignInProviderKind.Google, Arg.Any<CancellationToken>()).Returns(120);
        _balance.ReadAsync(Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>()).Returns(new ConnectionCheckResult(ConnectionCheckOutcome.Ok, 280m));
        _sms.CountIssuedAsync(Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(70);
        _telegramProbe.Target.Returns(ConnectionCheckTarget.Telegram);
        _telegramProbe.ProbeAsync(Arg.Any<CancellationToken>()).Returns(new ConnectionCheckResult(ConnectionCheckOutcome.Failing));
    }

    // Layer 4 (owner 2026-12-11): «баланс ≈ N днів» = balance ÷ the average daily spend of seven days, at the configured price.
    [Fact]
    public async Task TheSmsRunway_IsTheBalanceOverTheWeeksSpend()
    {
        var runway = await Client(new PlatformIntegrationsOptions { SmsPricePerMessage = 1.5m }).GetSmsRunwayAsync(Operator, CancellationToken.None);

        Assert.Equal(new SmsRunway(280m, 18), runway);
        await _sms.Received(1).CountIssuedAsync(Now.AddDays(-7), Now, Arg.Any<CancellationToken>());
        await _balance.Received(1).ReadAsync(GetSmsRunwayForOperatorHandler.BalanceMaxAge, Arg.Any<CancellationToken>());
    }

    // #12605 (owner 2026-12-11): the table makes no call to the SMS provider, so a slow one cannot hold the page.
    [Fact]
    public async Task TheTable_DoesNotAskTheSmsProvider()
    {
        var rows = (await Client().GetProvidersAsync(Operator, CancellationToken.None)).Value!;

        Assert.Equal(6, rows.Count);
        await _balance.DidNotReceive().ReadAsync(Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ABalanceReadThatThrows_IsUnavailable()
    {
        _balance.ReadAsync(Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>()).Returns<ConnectionCheckResult>(_ => throw new InvalidOperationException("down"));

        var runway = await Client().GetSmsRunwayAsync(Operator, CancellationToken.None);

        Assert.True(runway.Failed);
    }

    // #12605: a provider slower than the budget is cut off; the answer is «could not read», within about the budget, not the client's 10 s.
    [Fact]
    public async Task ABalanceSlowerThanTheBudget_IsCutOff_AndUnavailable()
    {
        _balance.ReadAsync(Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                await Task.Delay(TimeSpan.FromSeconds(30), call.ArgAt<CancellationToken>(1));
                return new ConnectionCheckResult(ConnectionCheckOutcome.Ok, 280m);
            });
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var runway = await Client().GetSmsRunwayAsync(Operator, CancellationToken.None);

        Assert.True(runway.Failed);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"took {watch.Elapsed}");
        Assert.Equal(TimeSpan.FromSeconds(2), PlatformProvidersClient.SmsRunwayBudget);
    }

    [Fact]
    public async Task CheckConnection_GoesThroughTheAuditedHandler_ToTheServicesProbe()
    {
        var result = await Client().CheckConnectionAsync(Operator, ConnectionCheckTarget.Telegram, CancellationToken.None);

        Assert.Equal(ConnectionCheckOutcome.Failing, result!.Outcome);
        await _telegramProbe.Received(1).ProbeAsync(Arg.Any<CancellationToken>());
        _audit.Received(1).Add(Arg.Is<OperatorAuditEntry>(e => e.Action == OperatorAuditActions.ProviderConnectionCheck
            && e.SubjectKind == OperatorAuditSubjectKind.IntegrationProvider));
    }

    [Fact]
    public async Task ACheckWhoseAuditCannotBeWritten_AsksNothing_AndComesBackNull()
    {
        _audit.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(_ => throw new InvalidOperationException("db down"));

        var result = await Client().CheckConnectionAsync(Operator, ConnectionCheckTarget.Telegram, CancellationToken.None);

        Assert.Null(result);
        await _telegramProbe.DidNotReceive().ProbeAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(PlatformProvider.Monobank, ConnectionCheckTarget.Monobank)]
    [InlineData(PlatformProvider.Sms, ConnectionCheckTarget.Sms)]
    [InlineData(PlatformProvider.Telegram, ConnectionCheckTarget.Telegram)]
    [InlineData(PlatformProvider.LiqPay, null)]
    [InlineData(PlatformProvider.Google, null)]
    [InlineData(PlatformProvider.Facebook, null)]
    public void OnlyMonobankSmsAndTelegram_HaveACheck(PlatformProvider provider, ConnectionCheckTarget? target)
    {
        Assert.Equal(target, PlatformProvidersClient.CheckTargetOf(provider));
    }

    [Fact]
    public async Task EveryRow_ComesFromItsOwnModule_InTheBoardsOrder()
    {
        var section = await Client().GetProvidersAsync(Operator, CancellationToken.None);

        Assert.True(section.Known);
        var rows = section.Value!;
        Assert.Equal(Enum.GetValues<PlatformProvider>(), rows.Select(r => r.Provider));
        Assert.Equal((Now.AddMinutes(-2), 0), (rows[0].LastEventAtUtc, rows[0].FailuresIn24h));
        Assert.Equal((Now.AddMinutes(-14), 1), (rows[1].LastEventAtUtc, rows[1].FailuresIn24h));
        Assert.Equal((Now.AddSeconds(-20), (int?)null), (rows[2].LastEventAtUtc, rows[2].FailuresIn24h));
        Assert.Equal((Now.AddMinutes(-1), 2), (rows[3].LastEventAtUtc, rows[3].FailuresIn24h));
        Assert.Equal(PlatformProviderState.Failing, rows[3].State);
        Assert.Equal(PlatformProviderState.Quiet, rows[4].State);
        Assert.Equal((false, 3), (rows[5].SignIn!.Verified, rows[5].SignIn!.SpacesEnabled));
        Assert.Equal(PlatformProviderState.NotVerified, rows[5].State);
        Assert.Null(rows[0].SignIn);
    }

    [Fact]
    public async Task FailuresAreCounted_OverTheLast24Hours()
    {
        await Client().GetProvidersAsync(Operator, CancellationToken.None);

        await _payments.Received(1).GetActivityAsync(PaymentProvider.Monobank, Now.AddHours(-24), Arg.Any<CancellationToken>());
        await _notifications.Received(1).GetChannelActivityAsync(NotificationChannel.Telegram, Now.AddHours(-24), Arg.Any<CancellationToken>());
        await _integrations.Received(1).GetProviderActivityAsync(ExternalProvider.Google, Now.AddHours(-24), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task OneModulesOutage_LeavesOnlyItsRowUnknown()
    {
        _payments.GetActivityAsync(PaymentProvider.LiqPay, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns<ProviderActivity>(_ => throw new InvalidOperationException("payments down"));

        var rows = (await Client().GetProvidersAsync(Operator, CancellationToken.None)).Value!;

        Assert.Equal(PlatformProviderState.Unknown, rows[1].State);
        Assert.Equal((false, (DateTimeOffset?)null, (int?)null), (rows[1].ActivityKnown, rows[1].LastEventAtUtc, rows[1].FailuresIn24h));
        Assert.All(rows.Where(r => r.Provider != PlatformProvider.LiqPay), r => Assert.True(r.ActivityKnown));
    }

    [Fact]
    public async Task WithoutTheSignInFlags_TheTableIsUnknown_NeverWorksForADoorWithNoButton()
    {
        _verifications.VerifiedAsync(Arg.Any<CancellationToken>())
            .Returns<IReadOnlySet<SignInProviderKind>>(_ => throw new InvalidOperationException("platform down"));

        var section = await Client().GetProvidersAsync(Operator, CancellationToken.None);

        Assert.False(section.Known);
    }

    [Fact]
    public async Task TheKeyDate_IsReadFromConfiguration_AndAbsentWhereNobodyWroteOne()
    {
        var options = new PlatformIntegrationsOptions { KeyExpiresOn = { [PlatformProvider.Monobank] = new DateOnly(2027, 3, 2) } };

        var rows = (await Client(options).GetProvidersAsync(Operator, CancellationToken.None)).Value!;

        Assert.Equal(new DateOnly(2027, 3, 2), rows[0].KeyExpiresOn);
        Assert.All(rows.Skip(1), r => Assert.Null(r.KeyExpiresOn));
    }

    [Fact]
    public async Task MarkVerified_GoesThroughTheAuditedHandler()
    {
        var result = await Client().MarkVerifiedAsync(Operator, SignInProviderKind.Facebook, "Meta approved the app review", CancellationToken.None);

        Assert.True(result.Succeeded);
        _verifications.Received(1).Add(Arg.Is<SignInProviderVerification>(v => v.Provider == SignInProviderKind.Facebook && v.IsVerified));
        _audit.Received(1).Add(Arg.Is<OperatorAuditEntry>(e => e.Action == OperatorAuditActions.SignInProviderVerify));
        await _verifications.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ARefusal_ComesBackAsItsCode_AndSavesNothing()
    {
        var result = await Client().MarkVerifiedAsync(Operator, SignInProviderKind.Facebook, "short", CancellationToken.None);

        Assert.Equal((false, SignInProviderErrors.ReasonRequired), (result.Succeeded, result.ErrorCode));
        await _verifications.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private PlatformProvidersClient Client(PlatformIntegrationsOptions? options = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(_payments);
        services.AddSingleton(_notifications);
        services.AddSingleton(_integrations);
        services.AddSingleton(_sms);
        services.AddSingleton(_spaces);
        services.AddSingleton(_verifications);
        services.AddSingleton(_audit);
        services.AddSingleton<TimeProvider>(new FixedClock(Now));
        services.AddScoped<OperatorAuditTrail>();
        services.AddScoped<GetPaymentProviderActivityForOperatorHandler>();
        services.AddScoped<GetChannelActivityForOperatorHandler>();
        services.AddScoped<GetProviderActivityForOperatorHandler>();
        services.AddScoped<GetSmsLastIssuedForOperatorHandler>();
        services.AddScoped<GetSignInProvidersForOperatorHandler>();
        services.AddScoped<SignInProviderVerificationHandler>();
        services.AddSingleton(_balance);
        services.AddSingleton(_telegramProbe);
        services.AddScoped<GetSmsRunwayForOperatorHandler>();
        services.AddScoped<CheckProviderConnectionHandler>();
        var provider = services.BuildServiceProvider();

        return new PlatformProvidersClient(
            provider.GetRequiredService<IServiceScopeFactory>(),
            new FixedClock(Now),
            Options.Create(options ?? new PlatformIntegrationsOptions()),
            NullLogger<PlatformProvidersClient>.Instance);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
