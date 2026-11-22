// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Account;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// FlowOS#11048, layer 2 — the stand-state door and what it refuses. Every refusal here has a control beside it, because a refusal asserted alone passes for a door that refuses everything.
public sealed class StandStateDoorTests
{
    private static readonly string Secret = new('k', VerificationStandSession.MinSecretLength);
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

    private static long In(TimeSpan span) => (Now + span).ToUnixTimeSeconds();

    // ── the signature ──

    [Fact]
    public void AFreshSignatureForTheNamedState_IsAccepted()
    {
        var exp = In(TimeSpan.FromMinutes(10));

        Assert.True(VerificationStandSession.VerifyAction(Secret, "reset", "host-first-day", exp, VerificationStandSession.SignAction(Secret, "reset", "host-first-day", exp), Now));
    }

    [Fact]
    public void ASignatureForAnotherStateActionOrExpiry_IsRefused()
    {
        var exp = In(TimeSpan.FromMinutes(10));
        var sig = VerificationStandSession.SignAction(Secret, "reset", "host-first-day", exp);

        Assert.False(VerificationStandSession.VerifyAction(Secret, "reset", "host-filling", exp, sig, Now));
        Assert.False(VerificationStandSession.VerifyAction(Secret, "states", "host-first-day", exp, sig, Now));
        Assert.False(VerificationStandSession.VerifyAction(Secret, "reset", "host-first-day", exp + 60, sig, Now));
    }

    // A token minted for something else on the stand cannot be replayed to reset a state: the sign-in and the phone-code signatures are made over other payloads.
    [Fact]
    public void ASignInOrPhoneCodeSignature_CannotBeReplayedAsAReset()
    {
        var exp = In(TimeSpan.FromMinutes(10));

        Assert.False(VerificationStandSession.VerifyAction(Secret, "reset", "vstand.host@vstand.flowos.ua", exp, VerificationStandSession.Sign(Secret, "vstand.host@vstand.flowos.ua", exp), Now));
        Assert.False(VerificationStandSession.VerifyAction(Secret, "reset", "+999000111", exp, VerificationStandSession.SignPhone(Secret, "+999000111", exp), Now));
    }

    [Fact]
    public void AnExpiredOrOverlongOrForeignSecretOrEmptySignature_IsRefused()
    {
        var sigNow = VerificationStandSession.SignAction(Secret, "reset", "s", In(TimeSpan.FromMinutes(10)));

        Assert.False(VerificationStandSession.VerifyAction(Secret, "reset", "s", In(TimeSpan.FromSeconds(-1)), VerificationStandSession.SignAction(Secret, "reset", "s", In(TimeSpan.FromSeconds(-1))), Now));
        var long_ = In(VerificationStandSession.MaxLifetime + TimeSpan.FromMinutes(1));
        Assert.False(VerificationStandSession.VerifyAction(Secret, "reset", "s", long_, VerificationStandSession.SignAction(Secret, "reset", "s", long_), Now));
        Assert.False(VerificationStandSession.VerifyAction(new string('z', Secret.Length), "reset", "s", In(TimeSpan.FromMinutes(10)), sigNow, Now));
        Assert.False(VerificationStandSession.VerifyAction(Secret, "reset", "s", In(TimeSpan.FromMinutes(10)), "", Now));
        Assert.False(VerificationStandSession.VerifyAction("short", "reset", "s", In(TimeSpan.FromMinutes(10)), VerificationStandSession.SignAction("short", "reset", "s", In(TimeSpan.FromMinutes(10))), Now));
    }

    // ── where the routes exist ──

    private static WebApplication App(string environment, bool enabled)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.Services.Configure<VerificationStandOptions>(o =>
        {
            o.Enabled = enabled;
            o.Secret = Secret;
        });
        // The other routes of the door take these services; registered so the binder reads them as services and not as a body. Never resolved: no request is made.
        builder.Services.AddScoped<Microsoft.AspNetCore.Identity.SignInManager<FlowOS.Modules.Platform.Domain.Identity.FlowOSUser>>(_ => null!);
        builder.Services.AddScoped<Microsoft.AspNetCore.Identity.UserManager<FlowOS.Modules.Platform.Domain.Identity.FlowOSUser>>(_ => null!);
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddScoped<SyntheticSmsOutbox>(_ => null!);
        builder.Services.AddScoped<StandStateReset>(_ => null!);
        return builder.Build();
    }

    private static List<string> Routes(WebApplication app) =>
        ((IEndpointRouteBuilder)app).DataSources.SelectMany(d => d.Endpoints).OfType<RouteEndpoint>().Select(e => e.RoutePattern.RawText ?? "").ToList();

    [Fact]
    public void OnAStageWithTheSwitchOn_TheDoorHasTheTwoStateRoutes()
    {
        var routes = Routes(App("Staging", enabled: true).MapVerificationStandEndpoints());

        Assert.Contains("/stand/states", routes);
        Assert.Contains("/stand/states/{name}/reset", routes);
        Assert.Contains("/stand/states/{name}/archive", routes);
    }

    [Fact]
    public void WithTheSwitchOff_InProductionAndAnywhere_NoStateRouteIsRegistered()
    {
        Assert.DoesNotContain("/stand/states", Routes(App("Production", enabled: false).MapVerificationStandEndpoints()));
        Assert.DoesNotContain("/stand/states", Routes(App("Staging", enabled: false).MapVerificationStandEndpoints()));
        Assert.DoesNotContain("/stand/states/{name}/reset", Routes(App("Production", enabled: false).MapVerificationStandEndpoints()));
        Assert.DoesNotContain("/stand/states/{name}/archive", Routes(App("Production", enabled: false).MapVerificationStandEndpoints()));
        Assert.DoesNotContain("/stand/states/{name}/archive", Routes(App("Staging", enabled: false).MapVerificationStandEndpoints()));
    }

    [Fact]
    public void TheSwitchOnInProduction_AbortsTheBoot_BeforeAnyRouteExists()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => App("Production", enabled: true).MapVerificationStandEndpoints());

        Assert.StartsWith("verification_stand.forbidden_in_production", ex.Message, StringComparison.Ordinal);
    }

    // ── what a reset refuses ──

    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = "/";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    // The refusals come before a single service is read: the provider here throws on any resolution, so a refusal that reached it would fail the test with the wrong exception.
    private sealed class NoServices : IServiceProvider
    {
        public object? GetService(Type serviceType) => throw new InvalidOperationException("a refused reset must not read a service");
    }

    private static Task<StandResetResult> Reset(string environment, string state) =>
        new StandStateReset(new NoServices(), new Env(environment), TimeProvider.System, NullLogger<StandStateReset>.Instance).ResetAsync(state, CancellationToken.None);

    [Theory]
    [InlineData("Production", "host-first-day", "stand.forbidden_in_production")]
    [InlineData("production", "host-first-day", "stand.forbidden_in_production")]
    [InlineData("Staging", "no-such-state", "stand.state_unknown")]
    [InlineData("Staging", "host-reference-syntez", "stand.state_not_resettable")]
    public async Task AResetIsRefusedByName_BeforeAnythingIsRead(string environment, string state, string expected)
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Reset(environment, state));

        Assert.Equal(expected, ex.Message);
    }

    [Theory]
    [InlineData("Production", "host-first-day", "stand.forbidden_in_production")]
    [InlineData("Staging", "no-such-state", "stand.state_unknown")]
    [InlineData("Staging", "host-reference-syntez", "stand.state_not_resettable")]
    public async Task AnArchiveIsRefusedByName_BeforeAnythingIsRead_JustAsAResetIs(string environment, string state, string expected)
    {
        var door = new StandStateReset(new NoServices(), new Env(environment), TimeProvider.System, NullLogger<StandStateReset>.Instance);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => door.ArchiveStateAsync(state, CancellationToken.None));

        Assert.Equal(expected, ex.Message);
    }

    [Fact]
    public void AResetSignatureCannotBeReplayedAsAnArchive()
    {
        var exp = In(TimeSpan.FromMinutes(10));

        Assert.False(VerificationStandSession.VerifyAction(Secret, VerificationStandEndpoints.ArchiveAction, "host-first-day", exp, VerificationStandSession.SignAction(Secret, VerificationStandEndpoints.ResetAction, "host-first-day", exp), Now));
        Assert.True(VerificationStandSession.VerifyAction(Secret, VerificationStandEndpoints.ArchiveAction, "host-first-day", exp, VerificationStandSession.SignAction(Secret, VerificationStandEndpoints.ArchiveAction, "host-first-day", exp), Now));
    }

    [Fact]
    public async Task TheControl_AResettableStateOnAStage_GetsPastTheRefusals()
    {
        // It reaches the first service read, which the provider above refuses with ITS message — not one of the stand refusals.
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Reset("Staging", "host-first-day"));

        Assert.Equal("a refused reset must not read a service", ex.Message);
    }

    // ── what is resettable ──

    [Fact]
    public void EveryStateWithData_IsResettable_ExceptTheOneThatOwnsARealLookingAccount()
    {
        var notResettable = StandCatalog.All.Where(s => s.HasData && !StandScope.IsResettable(s)).Select(s => s.Name).ToList();

        Assert.Equal(["host-reference-syntez"], notResettable);
        Assert.All(StandCatalog.All.Where(s => !s.HasData), s => Assert.False(StandScope.IsResettable(s), s.Name));
    }

    [Theory]
    [InlineData("a@demo.flowos.ua", true)]
    [InlineData("a@vstand.flowos.ua", true)]
    [InlineData("a@mockups.flowos.ua", true)]
    [InlineData("a@DEMO.flowos.ua", true)]
    [InlineData("someone@gmail.com", false)]
    [InlineData("flowos-syntez@flowos.org", false)]
    [InlineData("a@evil-demo.flowos.ua.example", false)]
    public void OnlyAStandDomainIsAStandAccount(string email, bool expected) =>
        Assert.Equal(expected, StandScope.IsStandAccount(email));

    // ── what the list says about a state (flowos-ops#2902) ──

    [Fact]
    public void TheListing_CarriesTheSlugsAndTheAccountsOfAStateThatHasData_AndNoPassword()
    {
        var state = StandCatalog.All.First(s => s.HasData && s.Accounts.Count > 0 && s.Spaces.Count > 0);

        var listing = StandStateListing.Of(state);

        Assert.Equal(state.Name, listing.Name);
        Assert.Equal(state.Spaces, listing.Spaces);
        Assert.Equal(state.Accounts, listing.Accounts);
        Assert.All(listing.Accounts, a => Assert.Contains('@', a));
        var json = System.Text.Json.JsonSerializer.Serialize(listing, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        Assert.Contains("\"spaces\":[", json);
        Assert.Contains("\"accounts\":[", json);
        Assert.DoesNotContain("assword", json);   // a password is never listed; a session is minted by the stand-session door
    }

    [Fact]
    public void AStateWithNoDataYet_IsListedWithEmptySpacesAndAccounts_NotWithInventedOnes()
    {
        // No state of the catalogue is pending any more (every D4a state has its data), so the shape the listing must keep is held on a declared one.
        var pending = new StandState("declared-not-built", StandRole.Host, "A state declared before its data exists.", [], [], [], [], PendingLayer: 2);

        var listing = StandStateListing.Of(pending);

        Assert.False(listing.HasData);
        Assert.Empty(listing.Spaces);
        Assert.Empty(listing.Accounts);
        Assert.NotNull(listing.PendingLayer);
    }
}
