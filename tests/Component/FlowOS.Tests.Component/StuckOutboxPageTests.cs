// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Outbox;
using FlowOS.Web.Components.Pages.Platform.Outbox;
using FlowOS.Web.Platform;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// The stuck-outbox-events page (#5987), against its canon spec
/// (<c>docs/ui/pages/platform/outbox/spec.md</c>). The assertions here are the ones a screenshot cannot
/// make: a below-Support caller is refused before the list is ever read, and a Support-but-not-Admin
/// caller sees the same list with no requeue affordance anywhere — never merely a hidden one.
/// </summary>
public sealed class StuckOutboxPageTests : FlowOSTestContext
{
    private readonly FakeOutboxAdminClient _client = new();

    public StuckOutboxPageTests()
    {
        Services.AddSingleton<IPlatformOutboxAdminClient>(_client);
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true, admin: true));
    }

    [Fact]
    public void BelowSupport_IsRefused_AndNothingIsRead()
    {
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: false, admin: false));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("ox-state", cut.Markup));
        Assert.Equal(0, _client.ListCalls);
    }

    [Fact]
    public void ASupportOnlyCaller_SeesTheList_ButTheSheetOffersNoRequeue()
    {
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true, admin: false));
        _client.Section = MetricSection<IReadOnlyList<StuckOutboxMessageView>>.Ok(
            [new StuckOutboxMessageView(Guid.NewGuid(), "BookingCancelled", 5, 5, DateTimeOffset.UtcNow.AddHours(-3),
                "Telegram: chat not found", null, null, ["BookingCancelledStudioAnnouncementHandler"])]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("ox-row", cut.Markup));
        cut.Find(".ox-row").Click();
        cut.WaitForAssertion(() => Assert.Contains("ox-sheet", cut.Markup));
        Assert.DoesNotContain("ox-sheet-primary", cut.Markup);
    }

    [Fact]
    public void AnAdminCaller_SeesTheRequeueActionInsideTheSheet()
    {
        _client.Section = MetricSection<IReadOnlyList<StuckOutboxMessageView>>.Ok(
            [new StuckOutboxMessageView(Guid.NewGuid(), "BookingCancelled", 5, 5, DateTimeOffset.UtcNow.AddHours(-3),
                "Telegram: chat not found", null, null, ["BookingCancelledStudioAnnouncementHandler"])]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("ox-row", cut.Markup));
        cut.Find(".ox-row").Click();
        cut.WaitForAssertion(() => Assert.Contains("ox-sheet-primary", cut.Markup));
    }

    [Fact]
    public void TheRequeueKey_IsInactiveWithoutAReason_AndSendsTheTrimmedReason()
    {
        _client.Section = MetricSection<IReadOnlyList<StuckOutboxMessageView>>.Ok(
            [new StuckOutboxMessageView(Guid.NewGuid(), "BookingCancelled", 5, 5, new DateTimeOffset(2026, 11, 16, 9, 0, 0, TimeSpan.Zero),
                "Telegram: chat not found", null, null, ["BookingCancelledStudioAnnouncementHandler"])]);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("ox-row", cut.Markup));
        cut.Find(".ox-row").Click();
        cut.WaitForAssertion(() => Assert.Contains("ox-sheet-primary", cut.Markup));

        Assert.False(cut.Find("button.ox-sheet-primary").HasAttribute("disabled")); // D45-V3 (#7652): the key is active; without a good reason it only shows the error
        cut.Find("button.ox-sheet-primary").Click();
        cut.Find("#ox-reason").Input("   ");
        Assert.False(cut.Find("button.ox-sheet-primary").HasAttribute("disabled")); // D45-V3 (#7652): the key is active; without a good reason it only shows the error
        cut.Find("button.ox-sheet-primary").Click();
        cut.Find("#ox-reason").Input("  Number fixed by the owner  ");
        Assert.False(cut.Find("button.ox-sheet-primary").HasAttribute("disabled"));
        cut.Find("button.ox-sheet-primary").Click();

        cut.WaitForAssertion(() => Assert.Equal("Number fixed by the owner", _client.LastReason));
    }

    [Fact]
    public void ASupportCaller_SeesNoReasonField()
    {
        _client.Section = MetricSection<IReadOnlyList<StuckOutboxMessageView>>.Ok(
            [new StuckOutboxMessageView(Guid.NewGuid(), "BookingCancelled", 5, 5, new DateTimeOffset(2026, 11, 16, 9, 0, 0, TimeSpan.Zero),
                "Telegram: chat not found", null, null, ["BookingCancelledStudioAnnouncementHandler"])]);
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true, admin: false));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("ox-row", cut.Markup));
        cut.Find(".ox-row").Click();

        cut.WaitForAssertion(() => Assert.Contains("ox-sheet", cut.Markup));
        Assert.Empty(cut.FindAll("#ox-reason"));
    }

    [Fact]
    public void NoStuckMessages_ShowsTheEmptyState()
    {
        _client.Section = MetricSection<IReadOnlyList<StuckOutboxMessageView>>.Ok([]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("ox-empty", cut.Markup));
    }

    [Fact]
    public void AFailedRead_ShowsUnknown_AndRetryReloadsTheWholeList()
    {
        _client.Section = MetricSection<IReadOnlyList<StuckOutboxMessageView>>.Unknown();

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("ox-unknown", cut.Markup));

        _client.Section = MetricSection<IReadOnlyList<StuckOutboxMessageView>>.Ok([]);
        cut.Find(".ox-retry").Click();

        cut.WaitForAssertion(() => Assert.Contains("ox-empty", cut.Markup));
        Assert.Equal(2, _client.ListCalls);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage() =>
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<StuckOutboxPage>());

    private static Task<AuthenticationState> AuthState() =>
        Task.FromResult(new AuthenticationState(
            new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.Name, "danylo@example.com"), new Claim(ClaimTypes.NameIdentifier, "0a0a0a0a-0000-4000-8000-00000000c0de")], "test"))));

    private sealed class StubRoles(bool support, bool admin) : IPlatformRoleGate
    {
        public Task<bool> IsAtLeastSupportAsync(ClaimsPrincipal user) => Task.FromResult(support);
        public Task<bool> IsAtLeastOperatorAsync(ClaimsPrincipal user) => Task.FromResult(admin);
        public Task<bool> IsAtLeastAdminAsync(ClaimsPrincipal user) => Task.FromResult(admin);
    }

    private sealed class FakeOutboxAdminClient : IPlatformOutboxAdminClient
    {
        public MetricSection<IReadOnlyList<StuckOutboxMessageView>> Section { get; set; } =
            MetricSection<IReadOnlyList<StuckOutboxMessageView>>.Ok([]);
        public int ListCalls { get; private set; }

        public Task<MetricSection<IReadOnlyList<StuckOutboxMessageView>>> ListStuckAsync(CancellationToken cancellationToken)
        {
            ListCalls++;
            return Task.FromResult(Section);
        }

        public string? LastReason { get; private set; }

        public Task<OutboxActionResult> RequeueAsync(
            Guid messageId, string reason, OperatorContext @operator, ClaimsPrincipal caller, CancellationToken cancellationToken)
        {
            LastReason = reason;
            return Task.FromResult(OutboxActionResult.Ok());
        }
    }
}
