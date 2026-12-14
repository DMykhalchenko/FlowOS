// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.DeveloperPlatform.Application.Access;
using FlowOS.Modules.DeveloperPlatform.Application.Accounts;
using FlowOS.Modules.DeveloperPlatform.Application.Apps;
using FlowOS.Modules.DeveloperPlatform.Application.Consent;
using FlowOS.Modules.DeveloperPlatform.Application.Installations;
using FlowOS.Modules.DeveloperPlatform.Domain.Access;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Infrastructure.Persistence;
using FlowOS.Web.DeveloperPlatform;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #12887 layer 3 — the consent installs the app and its code buys tokens. Who runs which space is Platform's answer, so it is substituted.
[Trait("Category", "RequiresContainer")]
public sealed class ConsentTests
{
    private const string Redirect = "https://app.example.com/callback";
    private const string Verifier = "a-verifier-that-is-long-enough-for-the-test-0123456789";

    private static readonly PlatformActorId Owner = new(Guid.NewGuid());
    private static readonly TenantId Space = new(Guid.NewGuid());

    [Fact]
    public async Task Allowing_InstallsTheApp_AndItsCodeIsExchangedForTheVersionsScopes()
    {
        await using var factory = await PublicApiHost.StartAsync();
        var (app, secret) = await RegisterAsync(factory, [AppScope.BookingRead, AppScope.SchedulingRead]);

        var code = await AllowAsync(factory, Request(app), Space);

        await using var scope = factory.Services.CreateAsyncScope();
        var outcome = await scope.ServiceProvider.GetRequiredService<IssueApiTokensHandler>()
            .ExchangeCodeAsync(app.Value, secret, code!, Redirect, Verifier, CancellationToken.None);
        Assert.Equal([AppScope.SchedulingRead, AppScope.BookingRead], outcome.Pair!.Scopes);
    }

    [Fact]
    public async Task ASpaceThePersonDoesNotRun_GetsNothing()
    {
        await using var factory = await PublicApiHost.StartAsync();
        var (app, _) = await RegisterAsync(factory, [AppScope.BookingRead]);

        Assert.Null(await AllowAsync(factory, Request(app), new TenantId(Guid.NewGuid())));
        Assert.Equal(0, await InstallationsAsync(factory));
    }

    [Fact]
    public async Task ARequestThatIsNotTheAppsOwn_IsNotAQuestion()
    {
        await using var factory = await PublicApiHost.StartAsync();
        var (app, _) = await RegisterAsync(factory, [AppScope.BookingRead]);
        var (shop, _) = await RegisterAsync(factory, [AppScope.ShopRead]);

        Assert.Null(await DescribeAsync(factory, Request(app) with { RedirectUri = "https://evil.example.com/callback" }));
        Assert.Null(await DescribeAsync(factory, Request(app) with { CodeChallenge = "short" }));
        Assert.Null(await DescribeAsync(factory, Request(app) with { Asked = [AppScope.ClientReadFull] }));
        Assert.Null(await DescribeAsync(factory, Request(app) with { ClientId = Guid.NewGuid() }));
        // No words for Shop.Read are on a board yet.
        Assert.Null(await DescribeAsync(factory, Request(shop)));
    }

    [Fact]
    public async Task APrivateApp_IsOfferedOnlyToASpaceItsDeveloperRuns()
    {
        await using var factory = await PublicApiHost.StartAsync();
        var (app, _) = await RegisterAsync(factory, [AppScope.BookingRead]);

        var question = await DescribeAsync(factory, Request(app), developerRunsTheSpace: false);

        Assert.Empty(question!.Spaces);
    }

    [Fact]
    public async Task ANewVersion_SaysWhatItAdds_AndAllowingItWidensTheSameInstallation()
    {
        await using var factory = await PublicApiHost.StartAsync();
        var (app, _) = await RegisterAsync(factory, [AppScope.BookingRead]);
        await AllowAsync(factory, Request(app), Space);
        await AllowAsync(factory, Request(app), Space);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DeveloperPlatformDbContext>();
            var registration = await db.AppRegistrations.Include(a => a.Versions).SingleAsync(a => a.Id == app);
            var developer = await db.DeveloperAccounts.SingleAsync(d => d.Id == registration.DeveloperId);
            registration.PublishSelfService(developer, [AppScope.BookingRead, AppScope.MembershipRead], TimeProvider.System.GetUtcNow());
            await db.SaveChangesAsync();
        }

        var question = await DescribeAsync(factory, Request(app));
        Assert.Equal([AppScope.MembershipRead], Assert.Single(question!.Spaces).Added);

        Assert.NotNull(await AllowAsync(factory, Request(app), Space));
        Assert.Equal(1, await InstallationsAsync(factory));
        Assert.Empty(Assert.Single((await DescribeAsync(factory, Request(app)))!.Spaces).Added);
    }

    private static ConsentRequest Request(AppRegistrationId app) =>
        new(app.Value, Redirect, OpaqueSecret.ChallengeOf(Verifier), []);

    private static async Task<(AppRegistrationId App, string Secret)> RegisterAsync(PublicApiHost factory, AppScope[] scopes)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DeveloperPlatformDbContext>();
        var now = TimeProvider.System.GetUtcNow();
        var developer = DeveloperAccount.Register(new PlatformActorId(Guid.NewGuid()), "Dev", now);
        var app = AppRegistration.Register(developer, "App", now);
        app.PublishSelfService(developer, scopes, now);
        app.SetRedirectUri(developer, Redirect, now);
        var (_, secret) = app.IssueSecret(developer, now);
        db.AddRange(developer, app);
        await db.SaveChangesAsync();
        return (app.Id, secret);
    }

    private static ISpaceAuthority Authority(bool developerRunsTheSpace)
    {
        var authority = Substitute.For<ISpaceAuthority>();
        authority.GetSpacesOfAsync(Owner, Arg.Any<CancellationToken>()).Returns([Space]);
        authority.IsOwnerOrAdminAsync(Arg.Any<PlatformActorId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(developerRunsTheSpace);
        return authority;
    }

    private static DescribeConsentHandler Describe(IServiceProvider services, bool developerRunsTheSpace) => new(
        services.GetRequiredService<IAppRegistrationRepository>(), services.GetRequiredService<IDeveloperAccountRepository>(),
        services.GetRequiredService<ITenantAppInstallationRepository>(), Authority(developerRunsTheSpace));

    private static async Task<ConsentQuestion?> DescribeAsync(
        PublicApiHost factory, ConsentRequest request, bool developerRunsTheSpace = true)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await Describe(scope.ServiceProvider, developerRunsTheSpace).HandleAsync(request, Owner, CancellationToken.None);
    }

    private static async Task<string?> AllowAsync(PublicApiHost factory, ConsentRequest request, TenantId space)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var allow = new AllowConsentHandler(
            Describe(services, true), services.GetRequiredService<IAppRegistrationRepository>(),
            services.GetRequiredService<IDeveloperAccountRepository>(), services.GetRequiredService<ITenantAppInstallationRepository>(),
            services.GetRequiredService<IApiAccessStore>(), TimeProvider.System);
        return await allow.HandleAsync(request, Owner, space, CancellationToken.None);
    }

    private static async Task<int> InstallationsAsync(PublicApiHost factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DeveloperPlatformDbContext>().TenantAppInstallations.CountAsync();
    }
}
