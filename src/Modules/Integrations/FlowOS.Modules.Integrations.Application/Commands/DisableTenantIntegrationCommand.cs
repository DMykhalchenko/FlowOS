// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Domain.Enums;

namespace FlowOS.Modules.Integrations.Application.Commands;

public sealed record DisableTenantIntegrationCommand(
    TenantId TenantId,
    ExternalProvider Provider,
    ExternalCapability Capability,
    DateTimeOffset Now);

public sealed class DisableTenantIntegrationHandler
{
    private readonly ITenantIntegrationRepository _integrations;
    private readonly IExternalAccountRepository _accounts;
    private readonly ITenantCalendarSyncRecordRepository _calendarSyncRecords;
    private readonly IIntegrationEventLogger _eventLogger;

    public DisableTenantIntegrationHandler(
        ITenantIntegrationRepository integrations,
        IExternalAccountRepository accounts,
        ITenantCalendarSyncRecordRepository calendarSyncRecords,
        IIntegrationEventLogger eventLogger)
    {
        _integrations = integrations;
        _accounts = accounts;
        _calendarSyncRecords = calendarSyncRecords;
        _eventLogger = eventLogger;
    }

    public async Task<bool> HandleAsync(DisableTenantIntegrationCommand command, CancellationToken cancellationToken)
    {
        var integration = await _integrations.FindAsync(
            command.TenantId,
            command.Provider,
            command.Capability,
            cancellationToken).ConfigureAwait(false);

        if (integration is null)
        {
            return false;
        }

        integration.Deactivate(command.Now);

        var account = await _accounts.FindAsync(
            command.TenantId,
            command.Provider,
            command.Capability,
            cancellationToken).ConfigureAwait(false);

        account?.Revoke(command.Now);

        await _integrations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await _accounts.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // #4461 — a disabled calendar-sync integration must not leave orphaned GoogleEventId
        // references lying around; clear the tenant's own sync bookkeeping without touching Google's
        // side (the studio's calendar events remain exactly where they were, per the blueprint's
        // "does not delete events from Google Calendar" invariant).
        if (command.Capability == ExternalCapability.CalendarSync)
        {
            var activeRecords = await _calendarSyncRecords
                .ListActiveByTenantIntegrationAsync(integration.Id, cancellationToken).ConfigureAwait(false);

            foreach (var record in activeRecords)
            {
                record.MarkDeleted(command.Now);
            }

            if (activeRecords.Count > 0)
            {
                await _calendarSyncRecords.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        await _eventLogger.LogAsync(
            command.TenantId,
            command.Provider,
            command.Capability,
            IntegrationEventTypes.TenantIntegrationDisabled,
            idempotencyKey: null,
            errorCode: null,
            detail: null,
            command.Now,
            cancellationToken).ConfigureAwait(false);

        return true;
    }
}
