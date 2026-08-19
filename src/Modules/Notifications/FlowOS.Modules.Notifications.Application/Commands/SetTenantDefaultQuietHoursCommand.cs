// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;

namespace FlowOS.Modules.Notifications.Application.Commands;

// A StudioOwner/Admin sets the tenant's DEFAULT quiet-hours window (#2896). Tenant-scoped by construction —
// the TenantId is the studio the caller administers, resolved from the request's tenant context at the Web
// edge, never chosen freely. A separate command from SetTenantNotificationDefaults: the window is a validated
// multi-field concern (an invalid tz or empty span is refused by the aggregate) saved on its own.
public sealed record SetTenantDefaultQuietHoursCommand(
    TenantId TenantId,
    bool Enabled,
    TimeOnly Start,
    TimeOnly End,
    string TimeZoneId);

public sealed class SetTenantDefaultQuietHoursHandler
{
    private readonly ITenantNotificationDefaultsRepository _repository;

    public SetTenantDefaultQuietHoursHandler(ITenantNotificationDefaultsRepository repository)
        => _repository = repository;

    public async Task<TenantNotificationDefaultsDto> HandleAsync(
        SetTenantDefaultQuietHoursCommand command, CancellationToken cancellationToken)
    {
        var existing = await _repository.FindAsync(command.TenantId, cancellationToken).ConfigureAwait(false);

        if (existing is null)
        {
            // No defaults row yet: create one at the effective baseline (every on/off axis on) and set the
            // window on it, so a studio that configures quiet hours first does not silently flip its other
            // defaults.
            existing = TenantNotificationDefaults.Create(
                command.TenantId, operationalEnabled: true, emailEnabledByDefault: true, telegramEnabledByDefault: true);
            await _repository.AddAsync(existing, cancellationToken).ConfigureAwait(false);
        }

        existing.SetDefaultQuietHours(command.Enabled, command.Start, command.End, command.TimeZoneId);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return TenantNotificationDefaultsDto.From(existing);
    }
}
