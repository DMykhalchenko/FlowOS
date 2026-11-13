// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.GoogleCalendar;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;

namespace FlowOS.Modules.Integrations.Application.Queries;

// #3173 — replaces the settings tab's as-recorded last-sync/last-error for Google/CalendarSync with a
// real, live provider ping. Named a "query" (no domain event, side effect is bookkeeping only) even
// though it writes TenantIntegration's health fields — the same shape RecordError/MarkDegraded already
// use for a push-sync failure; this is a read-triggered instance of the identical state transition, not
// a new one. Invoked from IntegrationsAdminClient.GetStatusAsync right before it reads TenantIntegration,
// not a background job — an admin settings-tab load is a cheap, infrequent cadence for one Calendar API
// call per connected tenant.
public sealed record ProbeGoogleIntegrationHealthQuery(TenantId TenantId);

public sealed class ProbeGoogleIntegrationHealthHandler
{
    private readonly ITenantIntegrationRepository _integrations;
    private readonly IExternalAccountRepository _accounts;
    private readonly IGoogleCalendarAdapter _adapter;
    private readonly ICredentialEncryptionService _encryption;
    private readonly GoogleCalendarTokenRefreshCoordinator _tokenRefresh;

    public ProbeGoogleIntegrationHealthHandler(
        ITenantIntegrationRepository integrations,
        IExternalAccountRepository accounts,
        IGoogleCalendarAdapter adapter,
        ICredentialEncryptionService encryption,
        GoogleCalendarTokenRefreshCoordinator tokenRefresh)
    {
        _integrations = integrations;
        _accounts = accounts;
        _adapter = adapter;
        _encryption = encryption;
        _tokenRefresh = tokenRefresh;
    }

    // Never throws — a probe that crashes the settings tab it is meant to make more honest would be a
    // regression against the as-recorded display it replaces. Same discipline as SyncSessionToCalendarHandler.
    public async Task HandleAsync(ProbeGoogleIntegrationHealthQuery query, CancellationToken cancellationToken)
    {
        var integration = await _integrations
            .FindAsync(query.TenantId, ExternalProvider.Google, ExternalCapability.CalendarSync, cancellationToken)
            .ConfigureAwait(false);

        // Nothing to probe: no integration configured, disabled, or in a status a probe cannot move
        // (Pending/Inactive/Error all require an explicit Connect/Revoke action, not a ping's verdict).
        if (integration is not { IsEnabled: true } || integration.Status is not (IntegrationStatus.Active or IntegrationStatus.Degraded))
            return;

        var account = await _accounts
            .FindConnectedAsync(query.TenantId, ExternalProvider.Google, ExternalCapability.CalendarSync, cancellationToken)
            .ConfigureAwait(false);

        if (account is null)
            return;

        var now = DateTimeOffset.UtcNow;

        try
        {
            var accessToken = _encryption.Decrypt(account.AccessTokenRef, query.TenantId);
            var calendarId = await TenantFlowOsCalendar
                .ResolveAsync(account, query.TenantId, accessToken, now, _tokenRefresh, _adapter, _accounts, cancellationToken)
                .ConfigureAwait(false);
            await _tokenRefresh.ExecuteWithRefreshAsync(
                account, query.TenantId, accessToken, now,
                token => _adapter.PingAsync(token, calendarId, cancellationToken),
                cancellationToken).ConfigureAwait(false);

            // Already Active and the ping just confirmed it: nothing to write. Writing LastSyncAt here
            // would make it a "last probed" clock rather than "last real sync", conflating two different
            // facts the tab shows under one label.
            if (integration.Status == IntegrationStatus.Degraded)
                integration.MarkRecovered(now);
        }
        catch (InvalidOperationException ex)
        {
            integration.MarkDegraded(ex.Message, now);
        }

        await _integrations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
