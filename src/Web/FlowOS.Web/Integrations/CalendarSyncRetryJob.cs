// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Application.Commands;
using FlowOS.Modules.Integrations.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Integrations;

// TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4439) — follow-up from #4412: that task's outbox consumers
// bookkeep AttemptCount/LastError on a failed Google Calendar insert/delete but nothing actually
// re-drives a Failed record; it stayed Failed until the SAME session's outbox event happened to be
// redelivered, which the platform does not guarantee on any schedule. This job is the clock's payload
// (factored out of the timer for direct testability, mirroring PractitionerCalendarPullSyncJob/#4435):
// pick every TenantCalendarSyncRecord whose backoff has elapsed and re-invoke the same command handlers
// #4412 already wrote, exactly as if their outbox event had just been redelivered.
//
// Branches on GoogleEventId, not on a stored "what kind of failure was this" flag, because the record
// already encodes it: MarkSynced sets GoogleEventId and never clears it except on MarkDeleted, so a
// Failed record carrying one can only have gotten there via RemoveSessionFromCalendarHandler's delete
// path (the create path's own MarkFailed never sets GoogleEventId). A null GoogleEventId means the
// session was never synced — retry the create, using the payload SyncSessionToCalendarCommand cached on
// the record via CachePendingPayload (#4439) rather than re-reading Scheduling: Integrations carries no
// module edge to Scheduling, and this job must not add one.
public sealed class CalendarSyncRetryJob
{
    private readonly ITenantCalendarSyncRecordRepository _records;
    private readonly SyncSessionToCalendarHandler _sync;
    private readonly RemoveSessionFromCalendarHandler _remove;
    private readonly ILogger<CalendarSyncRetryJob> _logger;

    public CalendarSyncRetryJob(
        ITenantCalendarSyncRecordRepository records,
        SyncSessionToCalendarHandler sync,
        RemoveSessionFromCalendarHandler remove,
        ILogger<CalendarSyncRetryJob> logger)
    {
        _records = records;
        _sync = sync;
        _remove = remove;
        _logger = logger;
    }

    // Returns the count of records actually re-driven this run (a record skipped for missing payload
    // does not count).
    public async Task<int> RunAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var eligible = await _records.GetRetryEligibleAsync(now, cancellationToken).ConfigureAwait(false);
        if (eligible.Count == 0)
            return 0;

        var retried = 0;

        foreach (var record in eligible)
        {
            if (record.GoogleEventId is { } googleEventId)
            {
                await _remove
                    .HandleAsync(new RemoveSessionFromCalendarCommand(record.TenantId, record.SessionId), cancellationToken)
                    .ConfigureAwait(false);
                retried++;
                continue;
            }

            if (record.PendingTitle is null || record.PendingStartUtc is null || record.PendingEndUtc is null || record.PendingLocation is null)
            {
                // Predates #4439 (created before CachePendingPayload existed) or reached Failed through
                // some other path with no cached payload — nothing to retry a create with. Logged, not
                // silently skipped: this is exactly the "not silently abandoned" gap the task exists to
                // close, and a record stuck here needs a human to notice, not another tick's silent pass.
                _logger.LogWarning(
                    "CalendarSyncRetry: tenant {TenantId}/session {SessionId} is Failed with no GoogleEventId and no cached create payload — cannot retry, skipping.",
                    record.TenantId.Value, record.SessionId);
                continue;
            }

            await _sync
                .HandleAsync(
                    new SyncSessionToCalendarCommand(
                        record.TenantId, record.SessionId, record.PendingTitle,
                        record.PendingStartUtc.Value, record.PendingEndUtc.Value, record.PendingLocation),
                    cancellationToken)
                .ConfigureAwait(false);
            retried++;
        }

        return retried;
    }
}
