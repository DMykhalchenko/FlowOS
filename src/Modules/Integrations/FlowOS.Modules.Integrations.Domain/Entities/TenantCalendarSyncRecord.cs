// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Errors;
using FlowOS.Modules.Integrations.Domain.ValueObjects;

namespace FlowOS.Modules.Integrations.Domain.Entities;

// TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4408) — one row per (TenantId, SessionId): the outbox
// consumer's own record of whether a ScheduleCreated/ClassCancelled session has a corresponding Google
// Calendar event, and what that event's id is. A child of TenantIntegration's boundary — a studio's
// calendar sync is scoped to its own TenantIntegration row — but NOT itself an aggregate root: it
// raises no domain events (the outbox consumer that owns it reacts to Scheduling's events, not this
// record's own changes) and is never loaded or mutated except through that consumer's own workflow.
// IHasDomainEvents is deliberately not implemented, unlike TenantIntegration/ExternalAccount above.
public sealed class TenantCalendarSyncRecord : ITenantOwned
{
    public Guid Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public TenantIntegrationId TenantIntegrationId { get; private set; }
    public Guid SessionId { get; private set; }
    public string? GoogleEventId { get; private set; }
    public CalendarSyncState State { get; private set; }
    public string? LastError { get; private set; }
    public int AttemptCount { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private TenantCalendarSyncRecord() { } // for EF Core materialisation

    private TenantCalendarSyncRecord(
        Guid id, TenantId tenantId, TenantIntegrationId tenantIntegrationId, Guid sessionId, DateTimeOffset now)
    {
        Id = id;
        TenantId = tenantId;
        TenantIntegrationId = tenantIntegrationId;
        SessionId = sessionId;
        State = CalendarSyncState.Pending;
        AttemptCount = 0;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public static TenantCalendarSyncRecord Create(
        TenantId tenantId, TenantIntegrationId tenantIntegrationId, Guid sessionId, DateTimeOffset now)
        => new(Guid.NewGuid(), tenantId, tenantIntegrationId, sessionId, now);

    // A successful create/update against Google's API. GoogleEventId is set once, on the first success,
    // and never cleared by a later state change — a Failed transition after this point describes an
    // UPDATE attempt failing against an event that still exists, not the loss of the original one.
    // AttemptCount resets: a fresh success closes out whatever retry history led to it.
    public void MarkSynced(string googleEventId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(googleEventId);
        EnsureNotDeleted();

        GoogleEventId = googleEventId;
        State = CalendarSyncState.Synced;
        LastError = null;
        AttemptCount = 0;
        UpdatedAt = now;
    }

    // A create/update/delete attempt against Google's API failed. Retried by whatever schedule the
    // outbox consumer runs, not by this entity — it only bookkeeps the count and the reason.
    public void MarkFailed(string error, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(error);
        EnsureNotDeleted();

        State = CalendarSyncState.Failed;
        LastError = error;
        AttemptCount++;
        UpdatedAt = now;
    }

    // The session was cancelled and its Google event removed (or never existed to remove, for a
    // session that was Pending/Failed and never synced), or the owning TenantIntegration was disabled
    // (#4461) — either way the LOCAL reference is gone; GoogleEventId is cleared so nothing downstream
    // reads a stale id (the event itself, if any, is left untouched on Google's side in both cases).
    // Terminal and idempotent — a race between two deletion attempts must not throw, mirroring
    // TenantFeedToken.Disable's precedent in this module.
    public void MarkDeleted(DateTimeOffset now)
    {
        if (State == CalendarSyncState.Deleted)
            return;

        GoogleEventId = null;
        State = CalendarSyncState.Deleted;
        UpdatedAt = now;
    }

    private void EnsureNotDeleted()
    {
        if (State == CalendarSyncState.Deleted)
            throw new InvalidOperationException(IntegrationErrors.CalendarSyncRecordDeleted);
    }
}
