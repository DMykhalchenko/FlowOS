// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Feeds;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #5456/review — StudioClassesPageTests only ever renders a hardcoded IPublicScheduleClient fake for
// the subscribe link, so it can prove the UI given a URL but never that PublicScheduleClient itself
// resolves the right URL from a real GetTenantFeedTokenForActorHandler + ITenantFeedTokenRepository —
// the same gap PublicScheduleClientInstructorTests closes for InstructorName. Exercises the real
// client end to end, through a real ServiceProvider child scope (ADR-0014), doubling only the
// repositories.
public sealed class PublicScheduleClientFeedSubscribeTests
{
    private const string Slug = "syntez";
    private const string WebhookBaseUrl = "https://flowos.in.ua/";
    private static readonly string SomeTokenRaw = new('A', 44);

    [Fact]
    public async Task ActiveToken_ReturnsTheIcalSubscribeUrl()
    {
        var tenant = ActiveTenant();
        var token = TenantFeedToken.Issue(tenant.Id, FeedKind.PublicCalendar, FeedTokenValue.From(SomeTokenRaw), DateTimeOffset.UtcNow);

        using var harness = Build(tenant, token);

        var url = await harness.Client.GetStudioFeedSubscribeUrlAsync(Slug, WebhookBaseUrl, CancellationToken.None);

        Assert.Equal($"https://flowos.in.ua/feeds/ical/{SomeTokenRaw}.ics", url);
    }

    [Fact]
    public async Task NoTokenRow_ReturnsNull()
    {
        var tenant = ActiveTenant();
        using var harness = Build(tenant, token: null);

        var url = await harness.Client.GetStudioFeedSubscribeUrlAsync(Slug, WebhookBaseUrl, CancellationToken.None);

        Assert.Null(url);
    }

    [Fact]
    public async Task DisabledToken_ReturnsNull()
    {
        var tenant = ActiveTenant();
        var token = TenantFeedToken.Issue(tenant.Id, FeedKind.PublicCalendar, FeedTokenValue.From(SomeTokenRaw), DateTimeOffset.UtcNow);
        token.Disable(DateTimeOffset.UtcNow);

        using var harness = Build(tenant, token);

        var url = await harness.Client.GetStudioFeedSubscribeUrlAsync(Slug, WebhookBaseUrl, CancellationToken.None);

        Assert.Null(url);
    }

    [Fact]
    public async Task UnknownTenantSlug_ReturnsNullWithoutQueryingTokens()
    {
        using var harness = Build(ActiveTenant(), token: null);

        var url = await harness.Client.GetStudioFeedSubscribeUrlAsync("not-a-real-slug", WebhookBaseUrl, CancellationToken.None);

        Assert.Null(url);
        await harness.Tokens.DidNotReceive().FindAsync(Arg.Any<TenantId>(), Arg.Any<FeedKind>(), Arg.Any<CancellationToken>());
    }

    // The regression this issue was actually filed for: the token repository being unavailable must
    // degrade to "no link" (a clean omission — the page still renders), never propagate and take down
    // the whole public schedule page render. Mirrors IcalFeedEndpoints.HandleAsync's own resilience.
    [Fact]
    public async Task TokenRepositoryThrows_ReturnsNullInsteadOfPropagating()
    {
        var tenant = ActiveTenant();
        using var harness = Build(tenant, token: null, tokens =>
            tokens.FindAsync(Arg.Any<TenantId>(), Arg.Any<FeedKind>(), Arg.Any<CancellationToken>())
                .Throws(new InvalidOperationException("The ConnectionString property has not been initialized.")));

        var url = await harness.Client.GetStudioFeedSubscribeUrlAsync(Slug, WebhookBaseUrl, CancellationToken.None);

        Assert.Null(url);
    }

    private static Tenant ActiveTenant() => Tenant.Create(TenantId.New(), "Синтез", Slug);

    private static Harness Build(Tenant tenant, TenantFeedToken? token, Action<ITenantFeedTokenRepository>? configure = null) =>
        new(tenant, token, configure);

    private sealed class Harness : IDisposable
    {
        private readonly ServiceProvider _provider;

        public PublicScheduleClient Client { get; }
        public ITenantFeedTokenRepository Tokens { get; }

        public Harness(Tenant tenant, TenantFeedToken? token, Action<ITenantFeedTokenRepository>? configure)
        {
            var tenants = Substitute.For<ITenantRepository>();
            tenants.FindBySlugAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(call => Task.FromResult((string)call[0] == tenant.Slug ? tenant : null));

            Tokens = Substitute.For<ITenantFeedTokenRepository>();
            Tokens.FindAsync(Arg.Any<TenantId>(), Arg.Any<FeedKind>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(token));
            configure?.Invoke(Tokens);

            var services = new ServiceCollection();
            services.AddScoped(_ => tenants);
            services.AddScoped(_ => Tokens);
            services.AddScoped<GetTenantFeedTokenForActorHandler>();
            services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);

            _provider = services.BuildServiceProvider();
            Client = new PublicScheduleClient(
                _provider.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<PublicScheduleClient>.Instance);
        }

        public void Dispose() => _provider.Dispose();
    }
}
