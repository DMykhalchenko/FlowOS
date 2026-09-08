using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Domain;

// State machine per docs/architecture/domain/integration-ownership-blueprint.md:
// Disconnected -> Connecting -> Connected -> Syncing -> {Connected | Degraded} -> ...
public sealed class PractitionerIntegrationTests
{
    private static PractitionerIntegration CreateDisconnected() =>
        PractitionerIntegration.Create(PlatformActorId.New(), PractitionerIntegrationProvider.GoogleCalendar);

    private static OAuthCredential SomeCredential() => OAuthCredential.From("encrypted-token-payload");

    [Fact]
    public void Create_IsDisconnectedWithNoCredential()
    {
        var integration = CreateDisconnected();

        Assert.Equal(PractitionerIntegrationStatus.Disconnected, integration.Status);
        Assert.Null(integration.Credential);
    }

    [Fact]
    public void InitiateOAuth_FromDisconnected_MovesToConnecting()
    {
        var integration = CreateDisconnected();

        integration.InitiateOAuth();

        Assert.Equal(PractitionerIntegrationStatus.Connecting, integration.Status);
    }

    [Fact]
    public void InitiateOAuth_FromConnected_Throws()
    {
        var integration = CreateDisconnected();
        integration.InitiateOAuth();
        integration.MarkConnected(SomeCredential());

        var ex = Assert.Throws<InvalidOperationException>(integration.InitiateOAuth);
        Assert.Equal("practitioner_integration.cannot_initiate_oauth", ex.Message);
    }

    [Fact]
    public void MarkConnected_FromConnecting_StoresCredentialAndRaisesEvent()
    {
        var integration = CreateDisconnected();
        integration.InitiateOAuth();

        integration.MarkConnected(SomeCredential());

        Assert.Equal(PractitionerIntegrationStatus.Connected, integration.Status);
        Assert.Equal(SomeCredential(), integration.Credential);
        var evt = Assert.Single(integration.DomainEvents.OfType<PractitionerIntegrationConnected>());
        Assert.Equal(integration.Id, evt.IntegrationId);
        Assert.Equal(PractitionerIntegrationProvider.GoogleCalendar, evt.Provider);
    }

    [Fact]
    public void MarkConnected_WithoutInitiating_Throws()
    {
        var integration = CreateDisconnected();

        var ex = Assert.Throws<InvalidOperationException>(() => integration.MarkConnected(SomeCredential()));
        Assert.Equal("practitioner_integration.not_connecting", ex.Message);
    }

    [Fact]
    public void MarkOAuthFailed_FromConnecting_MovesToFailed()
    {
        var integration = CreateDisconnected();
        integration.InitiateOAuth();

        integration.MarkOAuthFailed();

        Assert.Equal(PractitionerIntegrationStatus.Failed, integration.Status);
    }

    [Fact]
    public void Dismiss_FromFailed_ReturnsToDisconnected()
    {
        var integration = CreateDisconnected();
        integration.InitiateOAuth();
        integration.MarkOAuthFailed();

        integration.Dismiss();

        Assert.Equal(PractitionerIntegrationStatus.Disconnected, integration.Status);
    }

    [Fact]
    public void Dismiss_WhenNotFailed_Throws()
    {
        var integration = CreateDisconnected();

        var ex = Assert.Throws<InvalidOperationException>(integration.Dismiss);
        Assert.Equal("practitioner_integration.not_failed", ex.Message);
    }

    // #5422 — for symmetry with MarkDegraded/RetrySync.
    [Fact]
    public void Dismiss_RaisesADismissedEvent()
    {
        var integration = CreateDisconnected();
        integration.InitiateOAuth();
        integration.MarkOAuthFailed();

        integration.Dismiss();

        var evt = Assert.Single(integration.DomainEvents.OfType<PractitionerIntegrationDismissed>());
        Assert.Equal(integration.ActorId, evt.ActorId);
        Assert.Equal(integration.Id, evt.IntegrationId);
    }

    private static PractitionerIntegration CreateConnected()
    {
        var integration = CreateDisconnected();
        integration.InitiateOAuth();
        integration.MarkConnected(SomeCredential());
        return integration;
    }

    [Fact]
    public void StartSync_FromConnected_MovesToSyncing()
    {
        var integration = CreateConnected();

        integration.StartSync();

        Assert.Equal(PractitionerIntegrationStatus.Syncing, integration.Status);
    }

    [Fact]
    public void StartSync_WhenNotConnected_Throws()
    {
        var integration = CreateDisconnected();

        var ex = Assert.Throws<InvalidOperationException>(integration.StartSync);
        Assert.Equal("practitioner_integration.not_connected", ex.Message);
    }

    [Fact]
    public void MarkSyncCompleted_FromSyncing_ReturnsToConnected()
    {
        var integration = CreateConnected();
        integration.StartSync();

        integration.MarkSyncCompleted();

        Assert.Equal(PractitionerIntegrationStatus.Connected, integration.Status);
    }

    [Fact]
    public void MarkDegraded_WithProviderError_MovesToDegraded()
    {
        var integration = CreateConnected();
        integration.StartSync();

        integration.MarkDegraded(IntegrationFailureReason.ProviderError);

        Assert.Equal(PractitionerIntegrationStatus.Degraded, integration.Status);
    }

    // DoD: "token-refresh-before-Degraded guard on expiry" — the blueprint's diagram draws a single
    // Syncing -> Degraded (SyncFailed) edge with no token-expiry branch. This task's interpretation
    // (documented on IntegrationFailureReason): a TokenExpired failure must not short-circuit straight
    // to Degraded — a caller must attempt a refresh first, and only report Degraded with ProviderError
    // or RefreshFailed once that attempt has been made (or has failed).
    [Fact]
    public void MarkDegraded_WithTokenExpired_ThrowsRequiringRefreshFirst()
    {
        var integration = CreateConnected();
        integration.StartSync();

        var ex = Assert.Throws<InvalidOperationException>(
            () => integration.MarkDegraded(IntegrationFailureReason.TokenExpired));

        Assert.Equal("practitioner_integration.token_refresh_required_before_degraded", ex.Message);
        Assert.Equal(PractitionerIntegrationStatus.Syncing, integration.Status);
    }

    [Fact]
    public void MarkDegraded_WithRefreshFailed_MovesToDegraded()
    {
        var integration = CreateConnected();
        integration.StartSync();

        integration.MarkDegraded(IntegrationFailureReason.RefreshFailed);

        Assert.Equal(PractitionerIntegrationStatus.Degraded, integration.Status);
    }

    // #4746 — persisted so Settings can tell "reconnect required" apart from "Google is down" instead of
    // one generic Degraded label for both (RetrySync() has no caller today and MarkDegraded's reason was
    // dropped on the floor after logging).
    [Fact]
    public void MarkDegraded_PersistsTheReasonOnTheAggregate()
    {
        var integration = CreateConnected();
        integration.StartSync();

        integration.MarkDegraded(IntegrationFailureReason.RefreshFailed);

        Assert.Equal(IntegrationFailureReason.RefreshFailed, integration.DegradeReason);
    }

    // #5422 — MarkDegraded raised no domain event, so nothing (an IOutboxEventHandler, and eventually a
    // practitioner-facing notification) could ever react to a sync going Degraded; the practitioner had
    // no way to learn about it short of opening Settings themselves. This only adds the event — no
    // consumer is wired yet.
    [Fact]
    public void MarkDegraded_RaisesADegradedEventCarryingTheReason()
    {
        var integration = CreateConnected();
        integration.StartSync();

        integration.MarkDegraded(IntegrationFailureReason.RefreshFailed);

        var evt = Assert.Single(integration.DomainEvents.OfType<PractitionerIntegrationDegraded>());
        Assert.Equal(integration.ActorId, evt.ActorId);
        Assert.Equal(integration.Id, evt.IntegrationId);
        Assert.Equal(PractitionerIntegrationProvider.GoogleCalendar, evt.Provider);
        Assert.Equal(IntegrationFailureReason.RefreshFailed, evt.Reason);
    }

    [Fact]
    public void RetrySync_FromDegraded_ReturnsToSyncing()
    {
        var integration = CreateConnected();
        integration.StartSync();
        integration.MarkDegraded(IntegrationFailureReason.ProviderError);

        integration.RetrySync();

        Assert.Equal(PractitionerIntegrationStatus.Syncing, integration.Status);
    }

    [Fact]
    public void RetrySync_ClearsTheDegradeReason()
    {
        var integration = CreateConnected();
        integration.StartSync();
        integration.MarkDegraded(IntegrationFailureReason.ProviderError);

        integration.RetrySync();

        Assert.Null(integration.DegradeReason);
    }

    [Fact]
    public void RetrySync_WhenNotDegraded_Throws()
    {
        var integration = CreateConnected();

        var ex = Assert.Throws<InvalidOperationException>(integration.RetrySync);
        Assert.Equal("practitioner_integration.not_degraded", ex.Message);
    }

    // #5422 — for symmetry with MarkDegraded: a subscriber that reacts to a sync going bad should also
    // be able to react to it recovering.
    [Fact]
    public void RetrySync_RaisesASyncRetriedEvent()
    {
        var integration = CreateConnected();
        integration.StartSync();
        integration.MarkDegraded(IntegrationFailureReason.ProviderError);

        integration.RetrySync();

        var evt = Assert.Single(integration.DomainEvents.OfType<PractitionerIntegrationSyncRetried>());
        Assert.Equal(integration.ActorId, evt.ActorId);
        Assert.Equal(integration.Id, evt.IntegrationId);
    }

    [Fact]
    public void Revoke_FromConnected_ClearsCredentialAndRaisesEvent()
    {
        var integration = CreateConnected();

        integration.Revoke();

        Assert.Equal(PractitionerIntegrationStatus.Disconnected, integration.Status);
        Assert.Null(integration.Credential);
        Assert.Contains(integration.DomainEvents, e => e is PractitionerIntegrationRevoked);
    }

    [Fact]
    public void Revoke_FromDegraded_ReturnsToDisconnected()
    {
        var integration = CreateConnected();
        integration.StartSync();
        integration.MarkDegraded(IntegrationFailureReason.ProviderError);

        integration.Revoke();

        Assert.Equal(PractitionerIntegrationStatus.Disconnected, integration.Status);
    }

    [Fact]
    public void Revoke_FromDegraded_ClearsTheDegradeReason()
    {
        var integration = CreateConnected();
        integration.StartSync();
        integration.MarkDegraded(IntegrationFailureReason.ProviderError);

        integration.Revoke();

        Assert.Null(integration.DegradeReason);
    }

    [Fact]
    public void Revoke_FromDisconnected_IsIdempotentNoOp()
    {
        var integration = CreateDisconnected();

        integration.Revoke();

        Assert.Equal(PractitionerIntegrationStatus.Disconnected, integration.Status);
        Assert.Empty(integration.DomainEvents);
    }

    [Fact]
    public void Revoke_WhileSyncing_Throws()
    {
        var integration = CreateConnected();
        integration.StartSync();

        var ex = Assert.Throws<InvalidOperationException>(integration.Revoke);
        Assert.Equal("practitioner_integration.cannot_revoke", ex.Message);
    }

    // #4417 — a GDPR-erasure sweep must clear every record for the actor regardless of how its last
    // OAuth attempt ended; Failed is the one non-Disconnected state Revoke() did not previously handle.
    [Fact]
    public void Revoke_FromFailed_ReturnsToDisconnected_AndRaisesEvent()
    {
        var integration = CreateDisconnected();
        integration.InitiateOAuth();
        integration.MarkOAuthFailed();

        integration.Revoke();

        Assert.Equal(PractitionerIntegrationStatus.Disconnected, integration.Status);
        Assert.Null(integration.Credential);
        Assert.Contains(integration.DomainEvents, e => e is PractitionerIntegrationRevoked);
    }

    // #4415 DoD: the credential must never be exposed on a domain event payload (a consumer or a log
    // line that serializes an event by reflection/ToString must never see it) — checked structurally
    // (no OAuthCredential-typed property exists on either event type) rather than by value, since a
    // structural guarantee cannot regress the way a "does not contain this one token" assertion could.
    [Fact]
    public void DomainEvents_NeverCarryAnOAuthCredentialTypedProperty()
    {
        var eventTypes = new[]
        {
            typeof(PractitionerIntegrationConnected),
            typeof(PractitionerIntegrationRevoked),
            typeof(PractitionerIntegrationDegraded),
            typeof(PractitionerIntegrationSyncRetried),
            typeof(PractitionerIntegrationDismissed),
        };

        foreach (var eventType in eventTypes)
        {
            var credentialProperty = eventType.GetProperties()
                .FirstOrDefault(p => p.PropertyType == typeof(OAuthCredential) || p.PropertyType == typeof(OAuthCredential?));

            Assert.True(credentialProperty is null, $"{eventType.Name} must not carry an OAuthCredential-typed property.");
        }
    }

    [Fact]
    public void MarkConnected_RaisedEvent_DoesNotContainTheCredentialValueInItsStringRepresentation()
    {
        var integration = CreateDisconnected();
        integration.InitiateOAuth();
        var credential = SomeCredential();

        integration.MarkConnected(credential);

        var evt = Assert.Single(integration.DomainEvents.OfType<PractitionerIntegrationConnected>());
        Assert.DoesNotContain(credential.EncryptedValue, evt.ToString());
    }

    // #4562 — a refreshed provider token replaces the credential WITHOUT moving the status, which is why
    // it cannot reuse MarkConnected: that one demands Connecting (the OAuth callback's transition), while
    // a refresh happens mid-life on a connection that is Connected, Syncing or Degraded.
    [Theory]
    [InlineData(PractitionerIntegrationStatus.Connected)]
    [InlineData(PractitionerIntegrationStatus.Syncing)]
    [InlineData(PractitionerIntegrationStatus.Degraded)]
    public void RotateCredential_ReplacesTheCredential_WithoutChangingTheStatus(PractitionerIntegrationStatus status)
    {
        var integration = InStatus(status);
        var rotated = OAuthCredential.From("rotated-blob");

        integration.RotateCredential(rotated);

        Assert.Equal(rotated, integration.Credential);
        Assert.Equal(status, integration.Status);
    }

    // Refused where there is no credential to rotate: a rotation on a Disconnected record would resurrect
    // a connection the practitioner — or a GDPR erasure — deliberately ended.
    [Fact]
    public void RotateCredential_OnADisconnectedIntegration_Throws()
    {
        var integration = CreateDisconnected();

        var ex = Assert.Throws<InvalidOperationException>(() => integration.RotateCredential(OAuthCredential.From("rotated-blob")));

        Assert.Equal("practitioner_integration.cannot_rotate_credential", ex.Message);
    }

    [Fact]
    public void RotateCredential_OnAFailedIntegration_Throws()
    {
        var integration = CreateDisconnected();
        integration.InitiateOAuth();
        integration.MarkOAuthFailed();

        Assert.Throws<InvalidOperationException>(() => integration.RotateCredential(OAuthCredential.From("rotated-blob")));
    }

    private static PractitionerIntegration InStatus(PractitionerIntegrationStatus status)
    {
        var integration = CreateDisconnected();
        integration.InitiateOAuth();
        integration.MarkConnected(SomeCredential());

        if (status is PractitionerIntegrationStatus.Syncing or PractitionerIntegrationStatus.Degraded)
            integration.StartSync();

        if (status == PractitionerIntegrationStatus.Degraded)
            integration.MarkDegraded(IntegrationFailureReason.ProviderError);

        return integration;
    }
}
