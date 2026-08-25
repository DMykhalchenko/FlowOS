// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Errors;

namespace FlowOS.Modules.Integrations.Application.Commands;

// TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4411) — the other half of ActivateTenantCalendarSyncCommand.
// Same authorization rule (CallerIsHost — see that command's remarks). Deliberately does NOT require the
// ExternalAccount to still be Connected, and works from any TenantIntegration status including Degraded:
// a studio must always be able to turn OFF a misbehaving sync, which is exactly the case a Degraded
// status describes.
public sealed record DeactivateTenantCalendarSyncCommand(TenantId TenantId, bool CallerIsHost, DateTimeOffset Now);

public sealed class DeactivateTenantCalendarSyncHandler
{
    private readonly ITenantIntegrationRepository _integrations;

    public DeactivateTenantCalendarSyncHandler(ITenantIntegrationRepository integrations) => _integrations = integrations;

    public async Task HandleAsync(DeactivateTenantCalendarSyncCommand command, CancellationToken cancellationToken)
    {
        if (!command.CallerIsHost)
            throw new InvalidOperationException(IntegrationErrors.CallerNotAuthorized);

        var integration = await _integrations.FindAsync(
            command.TenantId, ExternalProvider.Google, ExternalCapability.CalendarSync, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException(IntegrationErrors.TenantIntegrationNotFound);

        integration.Deactivate(command.Now);

        await _integrations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
