// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Practitioner.Domain.Integrations;

// TRC-PRACTITIONER-CALENDAR-002/TRC-GOOGLE-CALENDAR-001/TRC-INTEGRATIONS-OWNERSHIP-001 (#4432). One
// row per (PractitionerIntegrationId, TenantId, SessionId): the outbox consumer's own record of whether
// a practitioner's session has a corresponding event on their personal Google Calendar, and what that
// event's id is. Mirrors Integrations.TenantCalendarSyncRecord's shape and state machine.
//
// Despite PractitionerIntegration itself being platform-scoped (IPlatformOwned — the connection follows
// the practitioner across studios), this record is ITenantOwned: a practitioner's SESSION belongs to
// exactly one tenant, and PlatformScopeInvariantTests forbids an IPlatformOwned type from carrying a
// TenantId — the exact StudentStudioEdge violation (#2650) this shape must not repeat. Like
// StudioCollaboration elsewhere in this same platform-scoped PractitionerDbContext, a tenant-owned child
// entity can live in a platform-scoped context without a global query filter; every query here goes
// through explicit (PractitionerIntegrationId, TenantId, SessionId) indexing, never an ambient filter.
//
// Not an aggregate root: it raises no domain events (the outbox consumer that owns it reacts to
// Scheduling's events, not this record's own changes) and is never loaded or mutated except through
// that consumer's own workflow.
public sealed class PractitionerCalendarSyncRecord : INullableTenantOwned
{
    public Guid Id { get; private set; }
    // DEC-109 shape (G3, #10257): null for a class with no studio — an independent teacher's own class, whose
    // venue-less slot has no tenant. The key below is NULLS NOT DISTINCT for the same reason ActionItem's is.
    public TenantId? TenantId { get; private set; }
    public PractitionerIntegrationId PractitionerIntegrationId { get; private set; }
    public Guid SessionId { get; private set; }
    public string? GoogleEventId { get; private set; }

    // The Google calendar the event was written to; null means the primary one (a record made before the
    // secondary calendar, G3 #10257). The delete goes to this one, not to whichever the connection uses now.
    public string? GoogleCalendarId { get; private set; }
    public CalendarSyncState State { get; private set; }
    public string? LastError { get; private set; }
    public int AttemptCount { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private PractitionerCalendarSyncRecord() { } // for EF Core materialisation

    private PractitionerCalendarSyncRecord(
        Guid id, TenantId? tenantId, PractitionerIntegrationId practitionerIntegrationId, Guid sessionId, DateTimeOffset now)
    {
        Id = id;
        TenantId = tenantId;
        PractitionerIntegrationId = practitionerIntegrationId;
        SessionId = sessionId;
        State = CalendarSyncState.Pending;
        AttemptCount = 0;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public static PractitionerCalendarSyncRecord Create(
        TenantId? tenantId, PractitionerIntegrationId practitionerIntegrationId, Guid sessionId, DateTimeOffset now)
        => new(Guid.NewGuid(), tenantId, practitionerIntegrationId, sessionId, now);

    // A successful create/update against Google's API. GoogleEventId is set once, on the first success,
    // and never cleared by a later state change — a Failed transition after this point describes an
    // UPDATE attempt failing against an event that still exists, not the loss of the original one.
    // AttemptCount resets: a fresh success closes out whatever retry history led to it.
    public void MarkSynced(string googleEventId, DateTimeOffset now, string? googleCalendarId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(googleEventId);
        EnsureNotDeleted();

        GoogleEventId = googleEventId;
        GoogleCalendarId = googleCalendarId;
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
    // session that was Pending/Failed and never synced). Terminal and idempotent — a race between two
    // deletion attempts must not throw.
    public void MarkDeleted(DateTimeOffset now)
    {
        if (State == CalendarSyncState.Deleted)
            return;

        State = CalendarSyncState.Deleted;
        UpdatedAt = now;
    }

    private void EnsureNotDeleted()
    {
        if (State == CalendarSyncState.Deleted)
            throw new InvalidOperationException("practitioner_calendar_sync_record.deleted");
    }
}
