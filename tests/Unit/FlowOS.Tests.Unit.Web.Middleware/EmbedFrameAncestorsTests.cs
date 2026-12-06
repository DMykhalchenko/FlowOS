// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Embed;
using FlowOS.Web.Middleware;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// ADR-0024 §3 — the ONE place the app lets a foreign page frame it. Every case below except the first
// must end in the app-wide refusal (X-Frame-Options: DENY + frame-ancestors 'none'): the property under
// test is that the exception fails closed, so each refusal is asserted on the real response headers,
// through the real middleware, beside a positive control that proves the same harness can say "allowed".
public sealed class EmbedFrameAncestorsTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 10, 12, 0, 0, TimeSpan.Zero);
    private const string Slug = "sintez";

    private readonly ITenantRepository _tenants = Substitute.For<ITenantRepository>();
    private readonly IBookingWidgetSettingsRepository _settings = Substitute.For<IBookingWidgetSettingsRepository>();
    private readonly IProEntitlementQuery _pro = Substitute.For<IProEntitlementQuery>();
    private readonly Tenant _tenant = Tenant.Create(TenantId.New(), "Sintez", Slug);

    public EmbedFrameAncestorsTests()
    {
        _tenants.FindBySlugAsync(Slug, Arg.Any<CancellationToken>()).Returns(_tenant);
        _pro.IsProAsync(_tenant.Id, Arg.Any<CancellationToken>()).Returns(true);
        _settings.FindByTenantAsync(_tenant.Id, Arg.Any<CancellationToken>())
            .Returns(Declared(_tenant.Id, "https://studio.example", "https://www.studio.example"));
    }

    private static BookingWidgetSettings Declared(TenantId tenant, params string[] origins)
    {
        var settings = BookingWidgetSettings.Create(tenant, Now);
        foreach (var origin in origins)
            settings.AddOrigin(WidgetOrigin.Parse(origin), Now);
        return settings;
    }

    private (EmbedFrameAncestors Resolver, ServiceProvider Services) Build(
        bool flagOn = true, string environment = "Production", bool limitsOn = false, params string[] devAncestors)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(
            devAncestors.Select((o, i) => new KeyValuePair<string, string?>($"BookingWidget:DevFrameAncestors:{i}", o))).Build();
        var flags = Substitute.For<IReleaseFlagGate>();
        flags.IsEnabled(ReleaseFlags.BookingEmbedWidget).Returns(flagOn);
        flags.IsEnabled(ReleaseFlags.PlatformProLimits).Returns(limitsOn);
        var env = Substitute.For<IHostEnvironment>();
        env.EnvironmentName.Returns(environment);

        var services = new ServiceCollection();
        services.AddSingleton(_tenants);
        services.AddSingleton(_settings);
        services.AddSingleton(_pro);
        services.AddSingleton(flags);
        services.AddSingleton(Substitute.For<FlowOS.BuildingBlocks.Application.Entitlements.IPlanQuotaQuery>());
        services.AddScoped<FlowOS.Modules.Booking.Application.Quotas.WidgetSiteQuota>();
        services.AddScoped<GetBookingWidgetSettingsQueryHandler>();
        var provider = services.BuildServiceProvider();
        var resolver = new EmbedFrameAncestors(
            provider.GetRequiredService<IServiceScopeFactory>(), flags, env, config, NullLogger<EmbedFrameAncestors>.Instance);
        return (resolver, provider);
    }

    private static async Task<IHeaderDictionary> HeadersForAsync(string path, IEmbedFrameAncestors? resolver)
    {
        var services = new ServiceCollection();
        if (resolver is not null) services.AddSingleton(resolver);
        var context = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        context.Request.Path = path;
        var env = Substitute.For<IWebHostEnvironment>();
        env.EnvironmentName.Returns("Production");
        env.WebRootFileProvider.Returns(new NullFileProvider());

        await new SecurityHeadersMiddleware(_ => Task.CompletedTask, env, new ConfigurationBuilder().Build()).InvokeAsync(context);
        return context.Response.Headers;
    }

    private static void AssertRefused(IHeaderDictionary headers)
    {
        Assert.Equal("DENY", headers["X-Frame-Options"].ToString());
        Assert.EndsWith("frame-ancestors 'none'", headers["Content-Security-Policy"].ToString());
    }

    [Fact]
    public async Task ADeclaredStudio_IsFramedByItsOwnSitesOnly_AndXFrameOptionsIsOmitted()
    {
        var (resolver, _) = Build();

        var headers = await HeadersForAsync($"/embed/s/{Slug}", resolver);

        Assert.False(headers.ContainsKey("X-Frame-Options"));
        var csp = headers["Content-Security-Policy"].ToString();
        Assert.EndsWith("frame-ancestors https://studio.example https://www.studio.example", csp);
        Assert.Contains("script-src 'self';", csp);
        Assert.Contains("frame-src 'none';", csp);
        Assert.DoesNotContain("*", csp);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/s/sintez")]
    [InlineData("/s/sintez/book/0f8fad5b-d9cb-469f-a165-70867728950e")]
    [InlineData("/embed")]
    [InlineData("/embed/s")]
    [InlineData("/embed/s/")]
    [InlineData("/embed/s/sintez/anything")]
    [InlineData("/embed/v1/booking-door.js")]
    [InlineData("/embedded/s/sintez")]
    public async Task EveryOtherRoute_KeepsTheAppWideRefusal(string path)
    {
        var (resolver, _) = Build();

        AssertRefused(await HeadersForAsync(path, resolver));
    }

    [Fact]
    public async Task WithNoResolverRegistered_TheFrameIsRefused() =>
        AssertRefused(await HeadersForAsync($"/embed/s/{Slug}", resolver: null));

    [Fact]
    public async Task WhileTheReleaseFlagIsOff_TheFrameIsRefused_AndNothingIsRead()
    {
        var (resolver, _) = Build(flagOn: false);

        AssertRefused(await HeadersForAsync($"/embed/s/{Slug}", resolver));
        await _tenants.DidNotReceive().FindBySlugAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnUnknownSlug_IsRefused()
    {
        var (resolver, _) = Build();

        AssertRefused(await HeadersForAsync("/embed/s/no-such-studio", resolver));
    }

    // Tenant isolation: another studio's declared sites never leak onto this studio's frame.
    [Fact]
    public async Task AnotherStudiosSites_AreNotThisStudiosAncestors()
    {
        var other = Tenant.Create(TenantId.New(), "Other", "other");
        _tenants.FindBySlugAsync("other", Arg.Any<CancellationToken>()).Returns(other);
        _pro.IsProAsync(other.Id, Arg.Any<CancellationToken>()).Returns(true);
        _settings.FindByTenantAsync(other.Id, Arg.Any<CancellationToken>()).Returns(Declared(other.Id, "https://other.example"));
        var (resolver, _) = Build();

        var csp = (await HeadersForAsync("/embed/s/other", resolver))["Content-Security-Policy"].ToString();

        Assert.EndsWith("frame-ancestors https://other.example", csp);
        Assert.DoesNotContain("studio.example", csp);
    }

    [Fact]
    public async Task AStudioThatIsNotOnPro_IsRefused()
    {
        _pro.IsProAsync(_tenant.Id, Arg.Any<CancellationToken>()).Returns(false);
        var (resolver, _) = Build();

        AssertRefused(await HeadersForAsync($"/embed/s/{Slug}", resolver));
    }

    // D52-X66 (#12216): with Release.Platform.ProLimits on a studio without Pro is framed by the sites it declared.
    [Fact]
    public async Task AStudioThatIsNotOnPro_IsFramedByItsSites_WhileTheLimitsAreOn()
    {
        _pro.IsProAsync(_tenant.Id, Arg.Any<CancellationToken>()).Returns(false);
        var (resolver, _) = Build(limitsOn: true);

        var csp = (await HeadersForAsync($"/embed/s/{Slug}", resolver))["Content-Security-Policy"].ToString();
        Assert.Contains("https://studio.example", csp);
    }

    [Fact]
    public async Task AStudioWithNoDeclaredSite_IsRefused_EvenWhenDevOriginsAreConfigured()
    {
        _settings.FindByTenantAsync(_tenant.Id, Arg.Any<CancellationToken>()).Returns((BookingWidgetSettings?)null);
        var (resolver, _) = Build(environment: "Development", devAncestors: "http://127.0.0.1:8080");

        AssertRefused(await HeadersForAsync($"/embed/s/{Slug}", resolver));
    }

    [Fact]
    public async Task WhenTheLookupThrows_TheFrameIsRefused_AndTheFailureIsNotCached()
    {
        _tenants.FindBySlugAsync(Slug, Arg.Any<CancellationToken>()).ThrowsAsync(new TimeoutException());
        var (resolver, _) = Build();

        AssertRefused(await HeadersForAsync($"/embed/s/{Slug}", resolver));

        _tenants.FindBySlugAsync(Slug, Arg.Any<CancellationToken>()).Returns(_tenant);
        Assert.NotEmpty(await resolver.ForStudioAsync(Slug, CancellationToken.None));
    }

    [Fact]
    public async Task DevOrigins_JoinADeclaredList_InDevelopmentOnly_AndOnlyInHeaderSafeShape()
    {
        var (dev, _) = Build(environment: "Development",
            devAncestors: ["http://127.0.0.1:8080", "http://evil.example; script-src *", "https://*.example"]);
        var (prod, _) = Build(environment: "Production", devAncestors: "http://127.0.0.1:8080");

        Assert.Equal(
            ["https://studio.example", "https://www.studio.example", "http://127.0.0.1:8080"],
            await dev.ForStudioAsync(Slug, CancellationToken.None));
        Assert.Equal(
            ["https://studio.example", "https://www.studio.example"],
            await prod.ForStudioAsync(Slug, CancellationToken.None));
    }

    // Measured live before this existed: the unit-level headers were right and the frame still did not
    // render, because the Razor Components endpoint appends its own `frame-ancestors 'self'` policy and
    // antiforgery adds `X-Frame-Options: SAMEORIGIN` AFTER this middleware has run. Here the "framework"
    // is played by the test, which writes both headers and then starts the response.
    [Theory]
    [InlineData("/embed/s/sintez", true)]
    [InlineData("/s/sintez", false)]
    public async Task HeadersTheFrameworkAddsLater_AreOverriddenForAnAllowedFrameOnly(string path, bool framed)
    {
        var (resolver, _) = Build();
        var services = new ServiceCollection().AddSingleton<IEmbedFrameAncestors>(resolver).BuildServiceProvider();
        var response = new StartableResponseFeature();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Features.Set<Microsoft.AspNetCore.Http.Features.IHttpResponseFeature>(response);
        context.Request.Path = path;
        var env = Substitute.For<IWebHostEnvironment>();
        env.EnvironmentName.Returns("Production");

        await new SecurityHeadersMiddleware(ctx =>
        {
            ctx.Response.Headers.Append("Content-Security-Policy", "frame-ancestors 'self'");
            ctx.Response.Headers["X-Frame-Options"] = "SAMEORIGIN";
            return Task.CompletedTask;
        }, env, new ConfigurationBuilder().Build()).InvokeAsync(context);
        await response.StartAsync();

        var policies = context.Response.Headers["Content-Security-Policy"];
        if (framed)
        {
            Assert.False(context.Response.Headers.ContainsKey("X-Frame-Options"));
            var policy = Assert.Single(policies);
            Assert.EndsWith("frame-ancestors https://studio.example https://www.studio.example", policy);
        }
        else
        {
            Assert.Equal("SAMEORIGIN", context.Response.Headers["X-Frame-Options"].ToString());
            Assert.Equal(2, policies.Count);
            Assert.EndsWith("frame-ancestors 'none'", policies[0]);
        }
    }

    private sealed class StartableResponseFeature : Microsoft.AspNetCore.Http.Features.HttpResponseFeature
    {
        private readonly Stack<(Func<object, Task> Callback, object State)> _onStarting = new();

        public override void OnStarting(Func<object, Task> callback, object state) => _onStarting.Push((callback, state));

        public async Task StartAsync()
        {
            while (_onStarting.TryPop(out var entry))
                await entry.Callback(entry.State);
        }
    }

    // The slug in the URL is whatever a stranger typed. A differently-cased request must resolve the same
    // studio — and must not park a refusal under the real studio's cache key.
    [Fact]
    public async Task ADifferentlyCasedSlug_ResolvesTheSameStudio_AndCannotPoisonItsCacheEntry()
    {
        var (resolver, _) = Build();

        var shouted = await resolver.ForStudioAsync("SINTEZ", CancellationToken.None);
        var plain = await resolver.ForStudioAsync(Slug, CancellationToken.None);

        Assert.NotEmpty(shouted);
        Assert.Equal(shouted, plain);
    }

    [Fact]
    public async Task ARepeatedLookup_IsServedFromTheCache()
    {
        var (resolver, _) = Build();

        await resolver.ForStudioAsync(Slug, CancellationToken.None);
        await resolver.ForStudioAsync(Slug.ToUpperInvariant(), CancellationToken.None);

        await _tenants.Received(1).FindBySlugAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }
}
