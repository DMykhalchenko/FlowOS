// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Web.Components.Pages.Platform.Integrations;
using FlowOS.Web.Platform;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// The integrations/workers operability page (#5989), against its canon spec
/// (<c>docs/ui/pages/platform/integrations/spec.md</c>). The assertions here are the ones a screenshot
/// cannot make: a below-Support caller is refused before any section is fetched, an empty failures list
/// renders the good state rather than nothing, a stale worker is conveyed by dot AND text, and a failed
/// section shows Unknown with a Retry that refetches only its own section.
/// </summary>
public sealed class IntegrationsOperabilityPageTests : FlowOSTestContext
{
    private readonly FakeIntegrationsAdminClient _client = new();

    public IntegrationsOperabilityPageTests()
    {
        Services.AddSingleton<IPlatformIntegrationsAdminClient>(_client);
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true));
    }

    [Fact]
    public void BelowSupport_IsRefused_AndNoSectionIsEverFetched()
    {
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: false));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("ig-state", cut.Markup));
        Assert.Equal(0, _client.FailuresCalls);
        Assert.Equal(0, _client.WorkersCalls);
    }

    [Fact]
    public void NoFailures_ShowsTheEmptyState_NotNothing()
    {
        _client.Failures = OperabilitySection<IReadOnlyList<IntegrationFailureView>>.Ok([]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("ig-empty", cut.Markup));
    }

    [Fact]
    public void KnownFailures_GroupByStudio_AndRenderProviderAndCode()
    {
        _client.Failures = OperabilitySection<IReadOnlyList<IntegrationFailureView>>.Ok(
        [
            new IntegrationFailureView(Guid.NewGuid(), "Йога-простір", ExternalProvider.Google, "token_refresh_failed", 9, DateTimeOffset.UtcNow),
        ]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("ig-row", cut.Markup));
        Assert.Contains("Йога-простір", cut.Markup);
        Assert.Contains("token_refresh_failed", cut.Markup);
        Assert.Contains("9", cut.Markup);
    }

    [Fact]
    public void AStudioWhoseNameDidNotResolve_IsNamedAsSuchWithAShortId_NeverTheWholeGuid()
    {
        var tenantId = Guid.Parse("3f2a9c10-7b44-4e0d-9a51-0c6d2e8b1f77");
        _client.Failures = OperabilitySection<IReadOnlyList<IntegrationFailureView>>.Ok(
        [
            new IntegrationFailureView(tenantId, null, ExternalProvider.Google, "token_refresh_failed", 4, new DateTimeOffset(2026, 11, 18, 9, 0, 0, TimeSpan.Zero)),
        ]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal("Studio name unavailable · 3f2a…", cut.Find(".ig-sub-group").TextContent.Trim()));
        Assert.DoesNotContain("3f2a9c10", cut.Markup);
        Assert.Contains("token_refresh_failed", cut.Markup);
    }

    [Fact]
    public void AFailedFailuresSection_ShowsUnknownAndRetry_NeverAZeroOrEmpty()
    {
        _client.Failures = OperabilitySection<IReadOnlyList<IntegrationFailureView>>.Unknown();

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("ig-unknown", cut.Markup));
        Assert.DoesNotContain("ig-empty", cut.Markup);
        Assert.NotEmpty(cut.FindAll("button.ig-retry"));
    }

    [Fact]
    public void RetryButton_RefetchesOnlyItsOwnSection()
    {
        _client.Failures = OperabilitySection<IReadOnlyList<IntegrationFailureView>>.Unknown();
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("ig-unknown", cut.Markup));
        var workersCallsBeforeRetry = _client.WorkersCalls;

        _client.Failures = OperabilitySection<IReadOnlyList<IntegrationFailureView>>.Ok([]);
        cut.Find("button.ig-retry").Click();

        cut.WaitForAssertion(() => Assert.Contains("ig-empty", cut.Markup));
        Assert.Equal(workersCallsBeforeRetry, _client.WorkersCalls); // the other section was not re-fetched
        Assert.Equal(2, _client.FailuresCalls); // initial load + retry
    }

    [Fact]
    public void StaleWorker_IsConveyedByDotAndText_NeverColourAlone()
    {
        _client.Workers = OperabilitySection<IReadOnlyList<WorkerHeartbeatView>>.Ok(
        [
            new WorkerHeartbeatView("CalendarSyncRetryWorker", DateTimeOffset.UtcNow.AddMinutes(-10), null, TimeSpan.FromMinutes(10), true, "google.rate_limited"),
        ]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("ig-dot stale", cut.Markup));
        Assert.Contains("CalendarSyncRetryWorker", cut.Markup);
        Assert.Contains("google.rate_limited", cut.Markup);
    }

    [Fact]
    public void ActiveWorker_ShowsTheActiveDotAndText()
    {
        _client.Workers = OperabilitySection<IReadOnlyList<WorkerHeartbeatView>>.Ok(
        [
            new WorkerHeartbeatView("OutboxDrainWorker", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, TimeSpan.FromSeconds(5), false, null),
        ]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("ig-dot ok", cut.Markup));
        Assert.DoesNotContain("ig-dot stale", cut.Markup);
    }

    [Fact]
    public void EnvironmentLine_StatesTheEnvironmentByName()
    {
        var cut = RenderPage();

        // FlowOSTestContext registers a FakeHostEnvironment("Test") — see FlowOSTestContext.cs.
        cut.WaitForAssertion(() => Assert.Contains("Test", cut.Find(".ig-env").TextContent));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage() =>
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<IntegrationsOperabilityPage>());

    private static Task<AuthenticationState> AuthState() =>
        Task.FromResult(new AuthenticationState(
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "danylo@example.com")], "test"))));

    private sealed class StubRoles(bool support) : IPlatformRoleGate
    {
        public Task<bool> IsAtLeastSupportAsync(ClaimsPrincipal user) => Task.FromResult(support);
        public Task<bool> IsAtLeastOperatorAsync(ClaimsPrincipal user) => Task.FromResult(false);
        public Task<bool> IsAtLeastAdminAsync(ClaimsPrincipal user) => Task.FromResult(false);
    }

    private sealed class FakeIntegrationsAdminClient : IPlatformIntegrationsAdminClient
    {
        public OperabilitySection<IReadOnlyList<IntegrationFailureView>> Failures { get; set; } =
            OperabilitySection<IReadOnlyList<IntegrationFailureView>>.Ok([]);
        public OperabilitySection<IReadOnlyList<WorkerHeartbeatView>> Workers { get; set; } =
            OperabilitySection<IReadOnlyList<WorkerHeartbeatView>>.Ok([]);

        public int FailuresCalls { get; private set; }
        public int WorkersCalls { get; private set; }

        public Task<OperabilitySection<IReadOnlyList<IntegrationFailureView>>> GetFailuresAsync(CancellationToken cancellationToken)
        {
            FailuresCalls++;
            return Task.FromResult(Failures);
        }

        public Task<OperabilitySection<IReadOnlyList<WorkerHeartbeatView>>> GetWorkerHeartbeatsAsync(CancellationToken cancellationToken)
        {
            WorkersCalls++;
            return Task.FromResult(Workers);
        }
    }
}
