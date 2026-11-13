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
    // #4439 — the retry sweep's ceiling: a record that fails its MaxAttempts'th attempt goes Abandoned
    // instead of Failed, so the sweep query (State == Failed) naturally stops selecting it.
    public const int MaxAttempts = 5;

    public Guid Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public TenantIntegrationId TenantIntegrationId { get; private set; }
    public Guid SessionId { get; private set; }
    public string? GoogleEventId { get; private set; }

    // G3b (#10278) — the Google calendar the event was written to; null means the primary one (a record made
    // before the secondary calendar). Update and delete go to this one, not to whichever the connection uses now.
    public string? GoogleCalendarId { get; private set; }
    public CalendarSyncState State { get; private set; }
    public string? LastError { get; private set; }
    public int AttemptCount { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    // #4439 — a snapshot of the create-event payload (ScheduleCreated's own Title/Start/End/Location),
    // cached so a retry of a never-synced record does not need to re-query Scheduling (no
    // Integrations -> Scheduling module edge exists, and none should be added for this). Null for a
    // record that predates #4439 or that only ever went through the delete path — the retry sweep
    // skips a create-retry it has no payload for rather than guessing.
    public string? PendingTitle { get; private set; }
    public DateTimeOffset? PendingStartUtc { get; private set; }
    public DateTimeOffset? PendingEndUtc { get; private set; }
    public string? PendingLocation { get; private set; }

    // #4439 — when the retry sweep may next attempt this record; null once it leaves Failed (Synced,
    // Deleted, or Abandoned all stop being retried).
    public DateTimeOffset? NextRetryAtUtc { get; private set; }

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

    // #4439 — refreshed on every SyncSessionToCalendarHandler invocation for this record (new or
    // existing-Failed), so the retry sweep always has the payload the LATEST delivery carried, not
    // whatever the first one did.
    public void CachePendingPayload(string title, DateTimeOffset startUtc, DateTimeOffset endUtc, string location)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(location);

        PendingTitle = title;
        PendingStartUtc = startUtc;
        PendingEndUtc = endUtc;
        PendingLocation = location;
    }

    // A successful create/update against Google's API. GoogleEventId is set once, on the first success,
    // and never cleared by a later state change — a Failed transition after this point describes an
    // UPDATE attempt failing against an event that still exists, not the loss of the original one.
    // AttemptCount resets: a fresh success closes out whatever retry history led to it.
    public void MarkSynced(string googleEventId, DateTimeOffset now, string? googleCalendarId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(googleEventId);
        EnsureNotDeleted();

        GoogleEventId = googleEventId;
        if (googleCalendarId is not null)
            GoogleCalendarId = googleCalendarId;
        State = CalendarSyncState.Synced;
        LastError = null;
        AttemptCount = 0;
        NextRetryAtUtc = null;
        UpdatedAt = now;
    }

    // A create/update/delete attempt against Google's API failed. AttemptCount below MaxAttempts stays
    // Failed and schedules NextRetryAtUtc for the sweep (#4439's CalendarSyncRetryJob); the attempt that
    // reaches MaxAttempts goes Abandoned instead — terminal, no further NextRetryAtUtc, and distinct
    // from Failed so an operator reading the state column can tell "will retry" from "gave up".
    public void MarkFailed(string error, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(error);
        EnsureNotDeleted();

        LastError = error;
        AttemptCount++;
        UpdatedAt = now;

        if (AttemptCount >= MaxAttempts)
        {
            State = CalendarSyncState.Abandoned;
            NextRetryAtUtc = null;
        }
        else
        {
            State = CalendarSyncState.Failed;
            NextRetryAtUtc = now + BackoffDelayFor(AttemptCount);
        }
    }

    // Exponential, doubling from a 5-minute base — short enough that a transient Google 5xx clears
    // within the hour, long enough that a real outage does not turn into a tight poll loop. Indexed by
    // the AttemptCount that just failed (1-based): attempt 1 waits 5m, attempt 2 waits 10m, attempt 3
    // waits 20m, attempt 4 waits 40m; attempt 5 (== MaxAttempts) never reaches here — MarkFailed
    // routes it to Abandoned instead.
    private static TimeSpan BackoffDelayFor(int attemptCount)
        => TimeSpan.FromMinutes(5) * Math.Pow(2, attemptCount - 1);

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
        NextRetryAtUtc = null;
        UpdatedAt = now;
    }

    private void EnsureNotDeleted()
    {
        if (State == CalendarSyncState.Deleted)
            throw new InvalidOperationException(IntegrationErrors.CalendarSyncRecordDeleted);
    }
}
