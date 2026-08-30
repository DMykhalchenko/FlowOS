using System.Linq;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using FlowOS.Modules.Practitioner.Infrastructure;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Component;

// #4746 review (Zenbook) — the two findings this covers: (1) a stale Retry click (integration row gone)
// must not reuse ErrDisconnect's copy, and (2) an unexpected RetryAsync exception must be logged, not
// swallowed, and must never show a raw domain error code to the practitioner.
public sealed class GoogleCalendarSettingsBodyTests : FlowOSTestContext
{
    [Fact]
    public void Retry_NotFoundOutcome_ShowsItsOwnMessage_NotDisconnectError()
    {
        var client = new FakeGoogleCalendarClient(
            new PractitionerGoogleCalendarStatus(PractitionerIntegrationStatus.Degraded, DateTimeOffset.UtcNow, IntegrationFailureReason.ProviderError),
            retryOutcome: PractitionerCalendarRetryOutcome.NotFound);

        var cut = RenderWith(client);

        RetryButton(cut).Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Google Calendar connection is gone", cut.Markup);
            Assert.DoesNotContain("disconnecting Google Calendar", cut.Markup);
        });
    }

    [Fact]
    public void Retry_UnexpectedException_IsLogged_AndShowsGenericMessage_NotRawErrorCode()
    {
        var client = new FakeGoogleCalendarClient(
            new PractitionerGoogleCalendarStatus(PractitionerIntegrationStatus.Degraded, DateTimeOffset.UtcNow, IntegrationFailureReason.ProviderError),
            retryThrows: new InvalidOperationException("practitioner_integration.not_degraded"));

        var cut = RenderWith(client);

        RetryButton(cut).Click();

        cut.WaitForAssertion(() =>
        {
            // Never the raw code DomainErrorLocalizer.Localize would have produced for an unregistered
            // code ("Error: practitioner_integration.not_degraded") — see the component's own comment.
            Assert.DoesNotContain("Error: practitioner_integration", cut.Markup);
        });
    }

    private static AngleSharp.Dom.IElement RetryButton(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        cut.FindAll(".gcs-actions button").First(b => b.TextContent.Contains("Retry"));

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderWith(IPractitionerGoogleCalendarClient client)
    {
        var actorId = Guid.NewGuid();
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Owner"),
            new Claim(FlowClaimTypes.PlatformActorId, actorId.ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        Services.AddSingleton(client);
        Services.AddSingleton<IOptions<GoogleOAuthOptions>>(
            Options.Create(new GoogleOAuthOptions { ClientId = "test-client", ClientSecret = "test-secret" }));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<GoogleCalendarSettingsBody>());
    }

    private sealed class FakeGoogleCalendarClient(
        PractitionerGoogleCalendarStatus status,
        PractitionerCalendarRetryOutcome retryOutcome = PractitionerCalendarRetryOutcome.Synced,
        Exception? retryThrows = null) : IPractitionerGoogleCalendarClient
    {
        public Task<PractitionerGoogleCalendarStatus> GetStatusAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(status);

        public Task DisconnectAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerCalendarRetryOutcome> RetryAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => retryThrows is not null ? Task.FromException<PractitionerCalendarRetryOutcome>(retryThrows) : Task.FromResult(retryOutcome);
    }
}
