// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.GoogleCalendar;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Integrations.Application.Commands;

// TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4412) — internal command behind the ScheduleCreated outbox
// consumer; kept out of the public Command/Query Scope table (per the issue) because nothing outside
// this module's own Web-layer consumer calls it. "Internal" here means "not part of any user-facing
// contract", not the C# access modifier — IOutboxEventHandler implementations live in src/Web, a
// different assembly, so this type is public but undocumented as a product-facing command.
public sealed record SyncSessionToCalendarCommand(
    TenantId TenantId, Guid SessionId, string Title, DateTimeOffset StartUtc, DateTimeOffset EndUtc, string Location);

public sealed class SyncSessionToCalendarHandler
{
    private readonly ITenantIntegrationRepository _integrations;
    private readonly IExternalAccountRepository _accounts;
    private readonly ITenantCalendarSyncRecordRepository _records;
    private readonly IGoogleCalendarAdapter _adapter;
    private readonly ICredentialEncryptionService _encryption;
    private readonly GoogleCalendarTokenRefreshCoordinator _tokenRefresh;
    private readonly ILogger<SyncSessionToCalendarHandler> _logger;

    public SyncSessionToCalendarHandler(
        ITenantIntegrationRepository integrations,
        IExternalAccountRepository accounts,
        ITenantCalendarSyncRecordRepository records,
        IGoogleCalendarAdapter adapter,
        ICredentialEncryptionService encryption,
        GoogleCalendarTokenRefreshCoordinator tokenRefresh,
        ILogger<SyncSessionToCalendarHandler> logger)
    {
        _integrations = integrations;
        _accounts = accounts;
        _records = records;
        _adapter = adapter;
        _encryption = encryption;
        _tokenRefresh = tokenRefresh;
        _logger = logger;
    }

    // Never throws — the outbox interceptor already guarantees this runs post-commit, and this handler's
    // own caller (the ScheduleCreated consumer) must not fail back into a session-creation flow that has
    // already succeeded. Every failure path here ends in a bookkept TenantCalendarSyncRecord, not an
    // exception.
    public async Task HandleAsync(SyncSessionToCalendarCommand command, CancellationToken cancellationToken)
    {
        var integration = await _integrations
            .FindAsync(command.TenantId, ExternalProvider.Google, ExternalCapability.CalendarSync, cancellationToken)
            .ConfigureAwait(false);

        // No-op, not an error: most tenants have no calendar sync configured at all, and #4407's
        // Degraded status describes a connection that is otherwise fine — a session created while
        // Degraded should still be attempted, the same way a retry would be.
        if (integration is not { IsEnabled: true } || integration.Status is not (IntegrationStatus.Active or IntegrationStatus.Degraded))
            return;

        var account = await _accounts
            .FindConnectedAsync(command.TenantId, ExternalProvider.Google, ExternalCapability.CalendarSync, cancellationToken)
            .ConfigureAwait(false);

        // Defensive: IsEnabled without a connected account is a state the domain does not currently allow
        // to arise, but this handler must not assume it never will.
        if (account is null)
            return;

        var now = DateTimeOffset.UtcNow;
        var existing = await _records.FindAsync(command.TenantId, command.SessionId, cancellationToken).ConfigureAwait(false);

        // Idempotent on redelivery (IOutboxEventHandler's at-least-once contract): a record already
        // Synced for this session means an earlier delivery already succeeded — do not create a second
        // Google event for the same session.
        if (existing is { State: CalendarSyncState.Synced })
            return;

        var record = existing ?? TenantCalendarSyncRecord.Create(command.TenantId, integration.Id, command.SessionId, now);
        // #4439 — cached so the retry sweep can re-drive a Failed record without a live Scheduling read.
        record.CachePendingPayload(command.Title, command.StartUtc, command.EndUtc, command.Location);

        try
        {
            var accessToken = _encryption.Decrypt(account.AccessTokenRef, command.TenantId);
            var payload = new GoogleCalendarEventPayload(command.Title, command.StartUtc, command.EndUtc, command.Location, publicDescription: null);
            var calendarId = await TenantFlowOsCalendar
                .ResolveAsync(account, command.TenantId, accessToken, now, _tokenRefresh, _adapter, _accounts, cancellationToken)
                .ConfigureAwait(false);
            var googleEventId = await _tokenRefresh.ExecuteWithRefreshAsync(
                account, command.TenantId, accessToken, now,
                token => _adapter.InsertEventAsync(token, calendarId, payload, cancellationToken),
                cancellationToken).ConfigureAwait(false);

            record.MarkSynced(googleEventId, now, account.UsesAppCalendar ? calendarId : null);
        }
        catch (InvalidOperationException ex)
        {
            record.MarkFailed(ex.Message, now);

            // #4439 — Abandoned means the retry sweep will never pick this record up again; that must be
            // louder than an ordinary "will retry" failure, not the same LogWarning as every attempt before it.
            if (record.State == CalendarSyncState.Abandoned)
            {
                _logger.LogError(
                    ex, "Google Calendar sync abandoned for tenant {TenantId}/session {SessionId} after {AttemptCount} attempts — giving up.",
                    command.TenantId.Value, command.SessionId, record.AttemptCount);
            }
            else
            {
                _logger.LogWarning(
                    ex, "Google Calendar sync failed for tenant {TenantId}/session {SessionId} (attempt {AttemptCount} of {MaxAttempts}).",
                    command.TenantId.Value, command.SessionId, record.AttemptCount, TenantCalendarSyncRecord.MaxAttempts);
            }
        }

        if (existing is null)
            await _records.AddAsync(record, cancellationToken).ConfigureAwait(false);

        await _records.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
