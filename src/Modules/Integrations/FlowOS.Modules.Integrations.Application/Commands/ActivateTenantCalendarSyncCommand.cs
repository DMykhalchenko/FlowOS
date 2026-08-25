// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Errors;

namespace FlowOS.Modules.Integrations.Application.Commands;

// TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4411) — turns on studio shared Google Calendar sync
// (integration-ownership-blueprint.md Pattern A). CallerIsHost is the Application-layer authorization
// check the issue asked for: this codebase's actual role model has no distinct StudioOwner/StudioAdmin
// role (the blueprint's own vocabulary), only FlowOSRoles.Host — the Web endpoint that calls this
// resolves it from `user.IsInRole(FlowOSRoles.Host)`. A mere active collaborator, even one the studio
// trusts with classes, must never reach this: the blueprint is explicit that no practitioner may read
// or use the studio credential.
public sealed record ActivateTenantCalendarSyncCommand(TenantId TenantId, bool CallerIsHost, DateTimeOffset Now);

public sealed class ActivateTenantCalendarSyncHandler
{
    private readonly ITenantIntegrationRepository _integrations;
    private readonly IExternalAccountRepository _accounts;

    public ActivateTenantCalendarSyncHandler(ITenantIntegrationRepository integrations, IExternalAccountRepository accounts)
    {
        _integrations = integrations;
        _accounts = accounts;
    }

    public async Task HandleAsync(ActivateTenantCalendarSyncCommand command, CancellationToken cancellationToken)
    {
        if (!command.CallerIsHost)
            throw new InvalidOperationException(IntegrationErrors.CallerNotAuthorized);

        // "a Connected Google TenantIntegration" (issue text) — the OAuth connect flow (#3173) is what
        // creates and connects the ExternalAccount; activation cannot run ahead of it.
        var account = await _accounts.FindConnectedAsync(
            command.TenantId, ExternalProvider.Google, ExternalCapability.CalendarSync, cancellationToken)
            .ConfigureAwait(false);

        if (account is null)
            throw new InvalidOperationException(IntegrationErrors.AccountNotConnected);

        var integration = await _integrations.FindAsync(
            command.TenantId, ExternalProvider.Google, ExternalCapability.CalendarSync, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException(IntegrationErrors.TenantIntegrationNotFound);

        // Degraded means the connection itself is fine and a sync attempt failed mid-flight
        // (TenantIntegration.MarkDegraded's own remarks) — an explicit re-enable from that state is a
        // RECOVERY, not a fresh activation, so it keeps the aggregate's degraded-cause history coherent
        // (LastSyncAt stamped, LastError cleared) rather than silently re-running Activate's own reset.
        if (integration.Status == IntegrationStatus.Degraded)
            integration.MarkRecovered(command.Now);
        else
            integration.Activate(command.Now);

        await _integrations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
