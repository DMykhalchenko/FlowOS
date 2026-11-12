// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Events;

namespace FlowOS.Modules.Practitioner.Domain.Integrations;

// Platform-scoped (IPlatformOwned, no TenantId) per integration-ownership-blueprint.md: a practitioner's
// calendar connection follows them across every studio they collaborate with. One record per
// (ActorId, Provider) regardless of how many active StudioCollaborations the practitioner has — enforced
// as a database-level unique constraint by PractitionerIntegrationConfiguration, exercised by #4416's
// find-or-create OAuth-initiate path.
//
// #4399 deviates from this blueprint's stated PlatformDbContext placement: the Feature places this
// aggregate in PractitionerDbContext instead, alongside PractitionerProfile. That is a stated
// Feature-level decision, not a doc/code mismatch to reconcile here.
public sealed class PractitionerIntegration : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public PractitionerIntegrationId Id { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    public PractitionerIntegrationProvider Provider { get; private set; }
    public PractitionerIntegrationStatus Status { get; private set; }

    // Set by MarkDegraded, cleared on RetrySync/Revoke — #4746. Persisted so Settings can tell "reconnect
    // required" (RefreshFailed) from "Google is down" (ProviderError) instead of showing one generic
    // Degraded label for both.
    public IntegrationFailureReason? DegradeReason { get; private set; }

    // Encrypted at rest; populated by MarkConnected. See OAuthCredential — never exposed on a domain event.
    public OAuthCredential? Credential { get; private set; }

    // G3 (#10257) — a connection made after the move to non-sensitive scopes (calendar.app.created +
    // calendar.freebusy): FlowOS writes only to its own secondary calendar and reads availability as
    // free/busy. False for a connection made earlier with calendar.events, which keeps working on the
    // primary calendar until the person reconnects — nothing is migrated behind their back.
    public bool UsesAppCalendar { get; private set; }

    // The secondary calendar «FlowOS» on that person's Google account; null until it has been created.
    public string? FlowOsCalendarId { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private PractitionerIntegration() { }

    private PractitionerIntegration(PractitionerIntegrationId id, PlatformActorId actorId, PractitionerIntegrationProvider provider, DateTimeOffset now)
    {
        Id = id;
        ActorId = actorId;
        Provider = provider;
        Status = PractitionerIntegrationStatus.Disconnected;
        CreatedAtUtc = now;
        UpdatedAtUtc = now;
    }

    public static PractitionerIntegration Create(PlatformActorId actorId, PractitionerIntegrationProvider provider)
    {
        var now = DateTimeOffset.UtcNow;
        return new PractitionerIntegration(PractitionerIntegrationId.New(), actorId, provider, now);
    }

    // Disconnected -> Connecting. Idempotent from Connecting (a retried initiate should not fail).
    public void InitiateOAuth()
    {
        if (Status is not (PractitionerIntegrationStatus.Disconnected or PractitionerIntegrationStatus.Connecting))
            throw new InvalidOperationException("practitioner_integration.cannot_initiate_oauth");

        Status = PractitionerIntegrationStatus.Connecting;
        Touch();
    }

    // Connecting -> Connected (OAuthCallbackReceived, token stored encrypted).
    public void MarkConnected(OAuthCredential credential)
    {
        if (Status != PractitionerIntegrationStatus.Connecting)
            throw new InvalidOperationException("practitioner_integration.not_connecting");

        Credential = credential;
        Status = PractitionerIntegrationStatus.Connected;
        UsesAppCalendar = true;
        FlowOsCalendarId = null;
        Touch();
        AddDomainEvent(new PractitionerIntegrationConnected(ActorId, Id, Provider, UpdatedAtUtc));
    }

    // The secondary calendar exists on the person's account; remembered so a push never creates a second one.
    public void SetFlowOsCalendar(string calendarId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(calendarId);
        if (!UsesAppCalendar)
            throw new InvalidOperationException("practitioner_integration.not_app_calendar");

        FlowOsCalendarId = calendarId;
        Touch();
    }

    // Connecting -> Failed (OAuthCallbackFailed: user denied / provider error).
    public void MarkOAuthFailed()
    {
        if (Status != PractitionerIntegrationStatus.Connecting)
            throw new InvalidOperationException("practitioner_integration.not_connecting");

        Status = PractitionerIntegrationStatus.Failed;
        Touch();
    }

    // #4562 — a refreshed provider token replaces the stored credential WITHOUT touching the status.
    // Deliberately not MarkConnected: that one is the OAuth callback's transition and demands Connecting,
    // whereas a refresh happens mid-life, on a connection that is Connected, Syncing or Degraded. Failed
    // and Disconnected are refused because both have no credential to rotate — a rotation there would
    // resurrect a connection the practitioner (or a GDPR erasure) ended.
    public void RotateCredential(OAuthCredential credential)
    {
        if (Status is not (PractitionerIntegrationStatus.Connected
            or PractitionerIntegrationStatus.Syncing
            or PractitionerIntegrationStatus.Degraded))
            throw new InvalidOperationException("practitioner_integration.cannot_rotate_credential");

        Credential = credential;
        Touch();
    }

    // Connected -> Syncing (SyncTriggered).
    public void StartSync()
    {
        if (Status != PractitionerIntegrationStatus.Connected)
            throw new InvalidOperationException("practitioner_integration.not_connected");

        Status = PractitionerIntegrationStatus.Syncing;
        Touch();
    }

    // Syncing -> Connected (SyncCompleted).
    public void MarkSyncCompleted()
    {
        if (Status != PractitionerIntegrationStatus.Syncing)
            throw new InvalidOperationException("practitioner_integration.not_syncing");

        Status = PractitionerIntegrationStatus.Connected;
        Touch();
    }

    // Syncing -> Degraded (SyncFailed, provider error). Refuses TokenExpired — a token-expiry failure
    // must go through an attempted refresh first (see IntegrationFailureReason); only a reason that is
    // not TokenExpired (a genuine provider error, or a refresh that was already attempted and failed)
    // may transition to Degraded.
    public void MarkDegraded(IntegrationFailureReason reason)
    {
        if (Status != PractitionerIntegrationStatus.Syncing)
            throw new InvalidOperationException("practitioner_integration.not_syncing");

        if (reason == IntegrationFailureReason.TokenExpired)
            throw new InvalidOperationException("practitioner_integration.token_refresh_required_before_degraded");

        Status = PractitionerIntegrationStatus.Degraded;
        DegradeReason = reason;
        Touch();
        AddDomainEvent(new PractitionerIntegrationDegraded(ActorId, Id, Provider, reason, UpdatedAtUtc));
    }

    // Degraded -> Syncing (RetrySyncTriggered).
    public void RetrySync()
    {
        if (Status != PractitionerIntegrationStatus.Degraded)
            throw new InvalidOperationException("practitioner_integration.not_degraded");

        Status = PractitionerIntegrationStatus.Syncing;
        DegradeReason = null;
        Touch();
        AddDomainEvent(new PractitionerIntegrationSyncRetried(ActorId, Id, Provider, UpdatedAtUtc));
    }

    // Connected|Degraded|Failed -> Disconnected (RevokeAccess: user-initiated or GDPR erasure). Idempotent
    // from Disconnected so a retried GDPR-erasure sweep is a safe no-op. Failed is included (#4417) — a
    // GDPR erasure sweep must clear every record for the actor regardless of how its last OAuth attempt
    // ended, and Credential is already null in Failed so this only ever needs to move the status.
    public void Revoke()
    {
        if (Status == PractitionerIntegrationStatus.Disconnected)
            return;

        if (Status is not (PractitionerIntegrationStatus.Connected or PractitionerIntegrationStatus.Degraded or PractitionerIntegrationStatus.Failed))
            throw new InvalidOperationException("practitioner_integration.cannot_revoke");

        Credential = null;
        Status = PractitionerIntegrationStatus.Disconnected;
        DegradeReason = null;
        Touch();
        AddDomainEvent(new PractitionerIntegrationRevoked(ActorId, Id, Provider, UpdatedAtUtc));
    }

    // Failed -> Disconnected.
    public void Dismiss()
    {
        if (Status != PractitionerIntegrationStatus.Failed)
            throw new InvalidOperationException("practitioner_integration.not_failed");

        Status = PractitionerIntegrationStatus.Disconnected;
        Touch();
        AddDomainEvent(new PractitionerIntegrationDismissed(ActorId, Id, Provider, UpdatedAtUtc));
    }

    private void Touch() => UpdatedAtUtc = DateTimeOffset.UtcNow;

    private void AddDomainEvent(object domainEvent) => _domainEvents.Add(domainEvent);
}
