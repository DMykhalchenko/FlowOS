// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.GoogleCalendar;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Integrations.Application.Commands;

// TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4438) — internal command behind the ScheduleUpdated outbox
// consumer. See SyncSessionToCalendarCommand's remarks on "internal".
public sealed record UpdateSessionCalendarEventCommand(
    TenantId TenantId, Guid SessionId, string Title, DateTimeOffset StartUtc, DateTimeOffset EndUtc, string Location);

public sealed class UpdateSessionCalendarEventHandler
{
    private readonly ITenantCalendarSyncRecordRepository _records;
    private readonly IExternalAccountRepository _accounts;
    private readonly IGoogleCalendarAdapter _adapter;
    private readonly ICredentialEncryptionService _encryption;
    private readonly GoogleCalendarTokenRefreshCoordinator _tokenRefresh;
    private readonly ILogger<UpdateSessionCalendarEventHandler> _logger;

    public UpdateSessionCalendarEventHandler(
        ITenantCalendarSyncRecordRepository records,
        IExternalAccountRepository accounts,
        IGoogleCalendarAdapter adapter,
        ICredentialEncryptionService encryption,
        GoogleCalendarTokenRefreshCoordinator tokenRefresh,
        ILogger<UpdateSessionCalendarEventHandler> logger)
    {
        _records = records;
        _accounts = accounts;
        _adapter = adapter;
        _encryption = encryption;
        _tokenRefresh = tokenRefresh;
        _logger = logger;
    }

    // Never throws — same discipline as SyncSessionToCalendarHandler/RemoveSessionFromCalendarHandler.
    public async Task HandleAsync(UpdateSessionCalendarEventCommand command, CancellationToken cancellationToken)
    {
        var record = await _records.FindAsync(command.TenantId, command.SessionId, cancellationToken).ConfigureAwait(false);

        // No record: the session was never synced (no calendar integration at create time, or the
        // create-side sync itself failed and never reached Synced) — nothing on Google to update. A
        // failed record with no GoogleEventId is the same case: there is nothing to PUT against.
        if (record?.GoogleEventId is not { } googleEventId)
            return;

        // A session removed from the calendar (cancelled, or the integration since disabled — #4461
        // clears GoogleEventId on disable) stays removed; a reschedule of an already-cancelled session
        // does not resurrect its calendar event.
        if (record.State == CalendarSyncState.Deleted)
            return;

        var account = await _accounts
            .FindConnectedAsync(command.TenantId, ExternalProvider.Google, ExternalCapability.CalendarSync, cancellationToken)
            .ConfigureAwait(false);

        // Defensive, same as SyncSessionToCalendarHandler: a Synced record implies a connected account,
        // but this handler must not assume a disconnect can never race an edit.
        if (account is null)
            return;

        var now = DateTimeOffset.UtcNow;

        try
        {
            var accessToken = _encryption.Decrypt(account.AccessTokenRef, command.TenantId);
            var payload = new GoogleCalendarEventPayload(command.Title, command.StartUtc, command.EndUtc, command.Location, publicDescription: null);
            await _tokenRefresh.ExecuteWithRefreshAsync(
                account, command.TenantId, accessToken, now,
                token => _adapter.UpdateEventAsync(token, record.GoogleCalendarId ?? TenantFlowOsCalendar.PrimaryCalendarId, googleEventId, payload, cancellationToken),
                cancellationToken).ConfigureAwait(false);

            record.MarkSynced(googleEventId, now);
        }
        catch (InvalidOperationException ex)
        {
            record.MarkFailed(ex.Message, now);
            _logger.LogWarning(
                ex, "Google Calendar update failed for tenant {TenantId}/session {SessionId} (attempt {AttemptCount}).",
                command.TenantId.Value, command.SessionId, record.AttemptCount);
        }

        await _records.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
