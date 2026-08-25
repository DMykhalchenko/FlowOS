// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Errors;
using FlowOS.Modules.Integrations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Domain;

// TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4408).
public sealed class TenantCalendarSyncRecordTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_StartsInPendingState_WithZeroAttempts()
    {
        var tenant = TenantId.New();
        var integrationId = TenantIntegrationId.New();
        var sessionId = Guid.NewGuid();

        var record = TenantCalendarSyncRecord.Create(tenant, integrationId, sessionId, Now);

        Assert.Equal(CalendarSyncState.Pending, record.State);
        Assert.Equal(tenant, record.TenantId);
        Assert.Equal(integrationId, record.TenantIntegrationId);
        Assert.Equal(sessionId, record.SessionId);
        Assert.Equal(0, record.AttemptCount);
        Assert.Null(record.GoogleEventId);
        Assert.Null(record.LastError);
        Assert.Equal(Now, record.CreatedAt);
        Assert.Equal(Now, record.UpdatedAt);
    }

    [Fact]
    public void MarkSynced_FromPending_SetsSyncedAndStoresEventId()
    {
        var record = TenantCalendarSyncRecord.Create(TenantId.New(), TenantIntegrationId.New(), Guid.NewGuid(), Now);

        record.MarkSynced("google-event-1", Now.AddMinutes(1));

        Assert.Equal(CalendarSyncState.Synced, record.State);
        Assert.Equal("google-event-1", record.GoogleEventId);
        Assert.Null(record.LastError);
        Assert.Equal(Now.AddMinutes(1), record.UpdatedAt);
    }

    [Fact]
    public void MarkFailed_FromPending_IncrementsAttemptCount_AndRecordsError()
    {
        var record = TenantCalendarSyncRecord.Create(TenantId.New(), TenantIntegrationId.New(), Guid.NewGuid(), Now);

        record.MarkFailed("token expired", Now.AddMinutes(1));

        Assert.Equal(CalendarSyncState.Failed, record.State);
        Assert.Equal("token expired", record.LastError);
        Assert.Equal(1, record.AttemptCount);
    }

    [Fact]
    public void MarkFailed_Repeatedly_KeepsIncrementingAttemptCount()
    {
        var record = TenantCalendarSyncRecord.Create(TenantId.New(), TenantIntegrationId.New(), Guid.NewGuid(), Now);

        record.MarkFailed("first failure", Now.AddMinutes(1));
        record.MarkFailed("second failure", Now.AddMinutes(2));
        record.MarkFailed("third failure", Now.AddMinutes(3));

        Assert.Equal(3, record.AttemptCount);
        Assert.Equal("third failure", record.LastError);
    }

    // #4439 — below MaxAttempts, MarkFailed stays retryable and schedules the sweep's next look,
    // doubling from a 5-minute base each time.
    [Fact]
    public void MarkFailed_BelowMaxAttempts_StaysFailed_AndSchedulesExponentialBackoff()
    {
        var record = TenantCalendarSyncRecord.Create(TenantId.New(), TenantIntegrationId.New(), Guid.NewGuid(), Now);

        record.MarkFailed("attempt 1", Now.AddMinutes(1));
        Assert.Equal(CalendarSyncState.Failed, record.State);
        Assert.Equal(Now.AddMinutes(1) + TimeSpan.FromMinutes(5), record.NextRetryAtUtc);

        record.MarkFailed("attempt 2", Now.AddMinutes(2));
        Assert.Equal(CalendarSyncState.Failed, record.State);
        Assert.Equal(Now.AddMinutes(2) + TimeSpan.FromMinutes(10), record.NextRetryAtUtc);
    }

    // #4439 — the attempt that reaches MaxAttempts (5) goes Abandoned instead of Failed: terminal, no
    // further NextRetryAtUtc, so the retry sweep's query (State == Failed) stops selecting it forever.
    [Fact]
    public void MarkFailed_ReachingMaxAttempts_GoesAbandoned_WithNoFurtherRetry()
    {
        var record = TenantCalendarSyncRecord.Create(TenantId.New(), TenantIntegrationId.New(), Guid.NewGuid(), Now);

        for (var attempt = 1; attempt < TenantCalendarSyncRecord.MaxAttempts; attempt++)
            record.MarkFailed($"attempt {attempt}", Now.AddMinutes(attempt));

        Assert.Equal(CalendarSyncState.Failed, record.State);

        record.MarkFailed("final attempt", Now.AddMinutes(TenantCalendarSyncRecord.MaxAttempts));

        Assert.Equal(CalendarSyncState.Abandoned, record.State);
        Assert.Equal(TenantCalendarSyncRecord.MaxAttempts, record.AttemptCount);
        Assert.Null(record.NextRetryAtUtc);
    }

    // #4439 — a record revived by a fresh legitimate delivery (e.g. a redelivered ScheduleCreated) after
    // going Abandoned is not permanently locked out: MarkSynced still succeeds, resetting the count.
    [Fact]
    public void MarkSynced_AfterAbandoned_Succeeds_AndResetsAttemptCount()
    {
        var record = TenantCalendarSyncRecord.Create(TenantId.New(), TenantIntegrationId.New(), Guid.NewGuid(), Now);
        for (var attempt = 1; attempt <= TenantCalendarSyncRecord.MaxAttempts; attempt++)
            record.MarkFailed($"attempt {attempt}", Now.AddMinutes(attempt));
        Assert.Equal(CalendarSyncState.Abandoned, record.State);

        record.MarkSynced("google-event-1", Now.AddMinutes(30));

        Assert.Equal(CalendarSyncState.Synced, record.State);
        Assert.Equal(0, record.AttemptCount);
    }

    [Fact]
    public void MarkSynced_ClearsNextRetryAtUtc()
    {
        var record = TenantCalendarSyncRecord.Create(TenantId.New(), TenantIntegrationId.New(), Guid.NewGuid(), Now);
        record.MarkFailed("boom", Now.AddMinutes(1));
        Assert.NotNull(record.NextRetryAtUtc);

        record.MarkSynced("google-event-1", Now.AddMinutes(2));

        Assert.Null(record.NextRetryAtUtc);
    }

    [Fact]
    public void CachePendingPayload_StoresTheCreateEventFields()
    {
        var record = TenantCalendarSyncRecord.Create(TenantId.New(), TenantIntegrationId.New(), Guid.NewGuid(), Now);
        var start = Now.AddDays(1);
        var end = start.AddHours(1);

        record.CachePendingPayload("Yoga basics", start, end, "Studio A");

        Assert.Equal("Yoga basics", record.PendingTitle);
        Assert.Equal(start, record.PendingStartUtc);
        Assert.Equal(end, record.PendingEndUtc);
        Assert.Equal("Studio A", record.PendingLocation);
    }

    // A retry that finally succeeds resets the count — a fresh success closes out whatever retry
    // history led to it, rather than carrying a stale count forward into the next failure streak.
    [Fact]
    public void MarkSynced_AfterFailures_ResetsAttemptCount_AndClearsError()
    {
        var record = TenantCalendarSyncRecord.Create(TenantId.New(), TenantIntegrationId.New(), Guid.NewGuid(), Now);
        record.MarkFailed("first failure", Now.AddMinutes(1));
        record.MarkFailed("second failure", Now.AddMinutes(2));

        record.MarkSynced("google-event-1", Now.AddMinutes(3));

        Assert.Equal(CalendarSyncState.Synced, record.State);
        Assert.Equal(0, record.AttemptCount);
        Assert.Null(record.LastError);
    }

    // An UPDATE attempt (against an event already synced once) failing does not lose the id — the
    // Google event still exists, only the latest attempt to change it failed.
    [Fact]
    public void MarkFailed_AfterSynced_KeepsTheGoogleEventId()
    {
        var record = TenantCalendarSyncRecord.Create(TenantId.New(), TenantIntegrationId.New(), Guid.NewGuid(), Now);
        record.MarkSynced("google-event-1", Now.AddMinutes(1));

        record.MarkFailed("update rejected", Now.AddMinutes(2));

        Assert.Equal(CalendarSyncState.Failed, record.State);
        Assert.Equal("google-event-1", record.GoogleEventId);
        Assert.Equal(1, record.AttemptCount);
    }

    [Theory]
    [InlineData(CalendarSyncState.Pending)]
    [InlineData(CalendarSyncState.Synced)]
    [InlineData(CalendarSyncState.Failed)]
    [InlineData(CalendarSyncState.Abandoned)]
    public void MarkDeleted_FromAnyNonDeletedState_Succeeds(CalendarSyncState fromState)
    {
        var record = TenantCalendarSyncRecord.Create(TenantId.New(), TenantIntegrationId.New(), Guid.NewGuid(), Now);
        switch (fromState)
        {
            case CalendarSyncState.Synced:
                record.MarkSynced("google-event-1", Now.AddMinutes(1));
                break;
            case CalendarSyncState.Failed:
                record.MarkFailed("boom", Now.AddMinutes(1));
                break;
            case CalendarSyncState.Abandoned:
                for (var attempt = 1; attempt <= TenantCalendarSyncRecord.MaxAttempts; attempt++)
                    record.MarkFailed($"boom {attempt}", Now.AddMinutes(attempt));
                break;
        }

        record.MarkDeleted(Now.AddMinutes(5));

        Assert.Equal(CalendarSyncState.Deleted, record.State);
        Assert.Null(record.GoogleEventId);
    }

    // Idempotent: a race between two deletion attempts (the session cancelled twice, or a retried
    // outbox delivery) must not throw — mirrors TenantFeedToken.Disable's precedent in this module.
    [Fact]
    public void MarkDeleted_WhenAlreadyDeleted_IsANoOp()
    {
        var record = TenantCalendarSyncRecord.Create(TenantId.New(), TenantIntegrationId.New(), Guid.NewGuid(), Now);
        record.MarkDeleted(Now.AddMinutes(1));

        record.MarkDeleted(Now.AddMinutes(2));

        Assert.Equal(CalendarSyncState.Deleted, record.State);
        // The second (no-op) call does not touch UpdatedAt — only a real state change does.
        Assert.Equal(Now.AddMinutes(1), record.UpdatedAt);
    }

    [Fact]
    public void MarkSynced_WhenDeleted_Throws()
    {
        var record = TenantCalendarSyncRecord.Create(TenantId.New(), TenantIntegrationId.New(), Guid.NewGuid(), Now);
        record.MarkDeleted(Now.AddMinutes(1));

        var ex = Assert.Throws<InvalidOperationException>(() => record.MarkSynced("google-event-1", Now.AddMinutes(2)));

        Assert.Equal(IntegrationErrors.CalendarSyncRecordDeleted, ex.Message);
    }

    [Fact]
    public void MarkFailed_WhenDeleted_Throws()
    {
        var record = TenantCalendarSyncRecord.Create(TenantId.New(), TenantIntegrationId.New(), Guid.NewGuid(), Now);
        record.MarkDeleted(Now.AddMinutes(1));

        var ex = Assert.Throws<InvalidOperationException>(() => record.MarkFailed("too late", Now.AddMinutes(2)));

        Assert.Equal(IntegrationErrors.CalendarSyncRecordDeleted, ex.Message);
    }

    // Tenant isolation: two records for the same SessionId under different tenants are independent —
    // the unique constraint is (TenantId, SessionId), not SessionId alone, and nothing in the entity
    // itself should conflate them.
    [Fact]
    public void TwoTenants_CanHaveRecordsForTheSameSessionId_Independently()
    {
        var sessionId = Guid.NewGuid();
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();

        var recordA = TenantCalendarSyncRecord.Create(tenantA, TenantIntegrationId.New(), sessionId, Now);
        var recordB = TenantCalendarSyncRecord.Create(tenantB, TenantIntegrationId.New(), sessionId, Now);
        recordA.MarkSynced("event-a", Now.AddMinutes(1));

        Assert.Equal(CalendarSyncState.Synced, recordA.State);
        Assert.Equal(CalendarSyncState.Pending, recordB.State);
        Assert.NotEqual(recordA.Id, recordB.Id);
        Assert.Equal(sessionId, recordA.SessionId);
        Assert.Equal(sessionId, recordB.SessionId);
    }
}
