// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.GoogleCalendar;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Integrations.Application.Commands;

// TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4412) — internal command behind the ClassCancelled outbox
// consumer. See SyncSessionToCalendarCommand's remarks on "internal".
public sealed record RemoveSessionFromCalendarCommand(TenantId TenantId, Guid SessionId);

public sealed class RemoveSessionFromCalendarHandler
{
    private const string CalendarId = "primary";

    private readonly ITenantCalendarSyncRecordRepository _records;
    private readonly IExternalAccountRepository _accounts;
    private readonly IGoogleCalendarAdapter _adapter;
    private readonly ICredentialEncryptionService _encryption;
    private readonly GoogleCalendarTokenRefreshCoordinator _tokenRefresh;
    private readonly ILogger<RemoveSessionFromCalendarHandler> _logger;

    public RemoveSessionFromCalendarHandler(
        ITenantCalendarSyncRecordRepository records,
        IExternalAccountRepository accounts,
        IGoogleCalendarAdapter adapter,
        ICredentialEncryptionService encryption,
        GoogleCalendarTokenRefreshCoordinator tokenRefresh,
        ILogger<RemoveSessionFromCalendarHandler> logger)
    {
        _records = records;
        _accounts = accounts;
        _adapter = adapter;
        _encryption = encryption;
        _tokenRefresh = tokenRefresh;
        _logger = logger;
    }

    // Never throws — same discipline as SyncSessionToCalendarHandler.
    public async Task HandleAsync(RemoveSessionFromCalendarCommand command, CancellationToken cancellationToken)
    {
        var record = await _records.FindAsync(command.TenantId, command.SessionId, cancellationToken).ConfigureAwait(false);

        // No record: the session was never synced (no calendar integration at create time, or #4409's
        // Location-less RecurringSchedule path never even attempted it) — nothing to remove.
        if (record is null)
            return;

        // Idempotent on redelivery.
        if (record.State == CalendarSyncState.Deleted)
            return;

        var now = DateTimeOffset.UtcNow;

        // A record that never reached Synced (Pending/Failed) has no GoogleEventId — there is nothing on
        // Google's side to delete; only the local bookkeeping needs to move.
        if (record.GoogleEventId is { } googleEventId)
        {
            var account = await _accounts
                .FindConnectedAsync(command.TenantId, ExternalProvider.Google, ExternalCapability.CalendarSync, cancellationToken)
                .ConfigureAwait(false);

            // Best-effort against Google, mandatory locally — same principle as
            // RevokePractitionerIntegrationHandler (#4417): the local record must reflect "this session
            // is cancelled" even if the tenant has since disconnected calendar sync entirely (no account
            // to read a token from) or the delete call itself fails.
            if (account is not null)
            {
                try
                {
                    var accessToken = _encryption.Decrypt(account.AccessTokenRef, command.TenantId);
                    // IGoogleCalendarAdapter.DeleteEventAsync already tolerates 404/410 as success — no
                    // separate "not found" branch is needed here.
                    await _tokenRefresh.ExecuteWithRefreshAsync(
                        account, command.TenantId, accessToken, now,
                        token => _adapter.DeleteEventAsync(token, CalendarId, googleEventId, cancellationToken),
                        cancellationToken).ConfigureAwait(false);
                }
                catch (InvalidOperationException ex)
                {
                    record.MarkFailed(ex.Message, now);

                    // #4439 — same escalation as SyncSessionToCalendarHandler: Abandoned is terminal, the
                    // retry sweep will not see this record again.
                    if (record.State == CalendarSyncState.Abandoned)
                    {
                        _logger.LogError(
                            ex, "Google Calendar delete abandoned for tenant {TenantId}/session {SessionId} after {AttemptCount} attempts — local record left Failed forever, Google-side event may still exist.",
                            command.TenantId.Value, command.SessionId, record.AttemptCount);
                    }
                    else
                    {
                        _logger.LogWarning(
                            ex, "Google Calendar delete failed for tenant {TenantId}/session {SessionId} — local record left Failed, not Deleted (attempt {AttemptCount} of {MaxAttempts}).",
                            command.TenantId.Value, command.SessionId, record.AttemptCount, TenantCalendarSyncRecord.MaxAttempts);
                    }

                    await _records.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                    return;
                }
            }
        }

        record.MarkDeleted(now);
        await _records.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
