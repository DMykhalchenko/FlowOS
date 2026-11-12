// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;

namespace FlowOS.Modules.Integrations.Application.GoogleCalendar;

// G3b (#10278) — which Google calendar a studio's shared-calendar connection writes to. A connection made with the
// non-sensitive scope calendar.app.created writes only to a secondary calendar «FlowOS» that FlowOS creates on the
// account (once, remembered on the account); a connection made earlier with calendar.events keeps the primary one.
public static class TenantFlowOsCalendar
{
    public const string PrimaryCalendarId = "primary";
    public const string CalendarSummary = "FlowOS";

    // Throws InvalidOperationException when the calendar cannot be created: every caller already turns that into
    // its own bookkept failure, the same as any other Google call.
    public static async Task<string> ResolveAsync(
        ExternalAccount account, TenantId tenantId, string accessToken, DateTimeOffset now,
        GoogleCalendarTokenRefreshCoordinator tokenRefresh, IGoogleCalendarAdapter adapter, IExternalAccountRepository accounts,
        CancellationToken cancellationToken)
    {
        if (!account.UsesAppCalendar)
            return PrimaryCalendarId;

        if (account.FlowOsCalendarId is { } existing)
            return existing;

        var created = await tokenRefresh.ExecuteWithRefreshAsync(
            account, tenantId, accessToken, now,
            token => adapter.CreateCalendarAsync(token, CalendarSummary, cancellationToken),
            cancellationToken).ConfigureAwait(false);

        account.SetFlowOsCalendar(created, now);
        await accounts.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return created;
    }
}

public sealed record EnsureTenantFlowOsCalendarCommand(TenantId TenantId);

// Right after the connect callback, so the calendar is there before the first class. Best effort: a failure is
// repaired by the first sync, which resolves the calendar the same way.
public sealed class EnsureTenantFlowOsCalendarHandler
{
    private readonly IExternalAccountRepository _accounts;
    private readonly IGoogleCalendarAdapter _adapter;
    private readonly ICredentialEncryptionService _encryption;
    private readonly GoogleCalendarTokenRefreshCoordinator _tokenRefresh;
    private readonly TimeProvider _time;

    public EnsureTenantFlowOsCalendarHandler(
        IExternalAccountRepository accounts, IGoogleCalendarAdapter adapter, ICredentialEncryptionService encryption,
        GoogleCalendarTokenRefreshCoordinator tokenRefresh, TimeProvider time)
    {
        _accounts = accounts;
        _adapter = adapter;
        _encryption = encryption;
        _tokenRefresh = tokenRefresh;
        _time = time;
    }

    public async Task HandleAsync(EnsureTenantFlowOsCalendarCommand command, CancellationToken cancellationToken)
    {
        var account = await _accounts
            .FindConnectedAsync(command.TenantId, ExternalProvider.Google, ExternalCapability.CalendarSync, cancellationToken)
            .ConfigureAwait(false);

        if (account is not { UsesAppCalendar: true, FlowOsCalendarId: null })
            return;

        var accessToken = _encryption.Decrypt(account.AccessTokenRef, command.TenantId);
        await TenantFlowOsCalendar
            .ResolveAsync(account, command.TenantId, accessToken, _time.GetUtcNow(), _tokenRefresh, _adapter, _accounts, cancellationToken)
            .ConfigureAwait(false);
    }
}
