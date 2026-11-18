// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Components.Pages.Platform.Notifications;
using FlowOS.Web.Platform;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// The notifications/SMS operability page (#5988), against its canon spec
/// (<c>docs/ui/pages/platform/notifications/spec.md</c>). The assertions here are the ones a screenshot
/// cannot make: a below-Support caller is refused before any section is fetched, an empty failures list
/// renders the good state rather than nothing, and a failed section shows Unknown with a Retry that
/// refetches only its own section.
/// </summary>
public sealed class NotificationsOperabilityPageTests : FlowOSTestContext
{
    private readonly FakeNotificationsAdminClient _client = new();

    public NotificationsOperabilityPageTests()
    {
        Services.AddSingleton<IPlatformNotificationsAdminClient>(_client);
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true));
    }

    [Fact]
    public void BelowSupport_IsRefused_AndNoSectionIsEverFetched()
    {
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: false));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("nf-state", cut.Markup));
        Assert.Equal(0, _client.FailuresCalls);
        Assert.Equal(0, _client.SmsCalls);
    }

    [Fact]
    public void NoFailures_ShowsTheEmptyState_NotNothing()
    {
        _client.Failures = OperabilitySection<IReadOnlyList<NotificationFailureView>>.Ok([]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("nf-empty", cut.Markup));
    }

    [Fact]
    public void KnownFailures_GroupByStudio_AndRenderChannelAndCode()
    {
        _client.Failures = OperabilitySection<IReadOnlyList<NotificationFailureView>>.Ok(
        [
            new NotificationFailureView(Guid.NewGuid(), "Йога-простір", NotificationChannel.Telegram, "chat_not_found", 7, DateTimeOffset.UtcNow),
        ]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("nf-row", cut.Markup));
        Assert.Contains("Йога-простір", cut.Markup);
        Assert.Contains("chat_not_found", cut.Markup);
        Assert.Contains("7", cut.Markup);
    }

    [Fact]
    public void AStudioWhoseNameDidNotResolve_IsNamedAsSuchWithAShortId_NeverTheWholeGuid()
    {
        var tenantId = Guid.Parse("3f2a9c10-7b44-4e0d-9a51-0c6d2e8b1f77");
        _client.Failures = OperabilitySection<IReadOnlyList<NotificationFailureView>>.Ok(
        [
            new NotificationFailureView(tenantId, null, NotificationChannel.Telegram, "chat_not_found", 4, new DateTimeOffset(2026, 11, 18, 9, 0, 0, TimeSpan.Zero)),
        ]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal("Studio name unavailable · 3f2a…", cut.Find(".nf-sub-group").TextContent.Trim()));
        Assert.DoesNotContain("3f2a9c10", cut.Markup);
        Assert.Contains("chat_not_found", cut.Markup);
    }

    [Fact]
    public void AFailedSection_ShowsUnknownAndRetry_NeverAZeroOrEmpty()
    {
        _client.Failures = OperabilitySection<IReadOnlyList<NotificationFailureView>>.Unknown();

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("nf-unknown", cut.Markup));
        Assert.DoesNotContain("nf-empty", cut.Markup);
        Assert.NotEmpty(cut.FindAll("button.nf-retry"));
    }

    [Fact]
    public void RetryButton_RefetchesOnlyItsOwnSection()
    {
        _client.Failures = OperabilitySection<IReadOnlyList<NotificationFailureView>>.Unknown();
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("nf-unknown", cut.Markup));
        var smsCallsBeforeRetry = _client.SmsCalls;

        _client.Failures = OperabilitySection<IReadOnlyList<NotificationFailureView>>.Ok([]);
        cut.Find("button.nf-retry").Click();

        cut.WaitForAssertion(() => Assert.Contains("nf-empty", cut.Markup));
        Assert.Equal(smsCallsBeforeRetry, _client.SmsCalls); // the other section was not re-fetched
        Assert.Equal(2, _client.FailuresCalls); // initial load + retry
    }

    [Fact]
    public void SmsCount_RendersEvenWhenZero()
    {
        _client.Sms = OperabilitySection<int>.Ok(0);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("nf-group", cut.Markup));
        Assert.DoesNotContain("nf-unknown", cut.Markup);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage() =>
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<NotificationsOperabilityPage>());

    private static Task<AuthenticationState> AuthState() =>
        Task.FromResult(new AuthenticationState(
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "danylo@example.com")], "test"))));

    private sealed class StubRoles(bool support) : IPlatformRoleGate
    {
        public Task<bool> IsAtLeastSupportAsync(ClaimsPrincipal user) => Task.FromResult(support);
        public Task<bool> IsAtLeastOperatorAsync(ClaimsPrincipal user) => Task.FromResult(false);
        public Task<bool> IsAtLeastAdminAsync(ClaimsPrincipal user) => Task.FromResult(false);
    }

    private sealed class FakeNotificationsAdminClient : IPlatformNotificationsAdminClient
    {
        public OperabilitySection<IReadOnlyList<NotificationFailureView>> Failures { get; set; } =
            OperabilitySection<IReadOnlyList<NotificationFailureView>>.Ok([]);
        public OperabilitySection<int> Sms { get; set; } = OperabilitySection<int>.Ok(0);

        public int FailuresCalls { get; private set; }
        public int SmsCalls { get; private set; }

        public Task<OperabilitySection<IReadOnlyList<NotificationFailureView>>> GetFailuresAsync(CancellationToken cancellationToken)
        {
            FailuresCalls++;
            return Task.FromResult(Failures);
        }

        public Task<OperabilitySection<int>> GetSmsIssuedCountAsync(CancellationToken cancellationToken)
        {
            SmsCalls++;
            return Task.FromResult(Sms);
        }
    }
}
