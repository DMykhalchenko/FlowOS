// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;

namespace FlowOS.Modules.Notifications.Application.Commands;

// A StudioOwner/Admin sets the tenant's notification defaults (#2863). Tenant-scoped by construction — the
// TenantId is the studio the caller administers, resolved from the request's tenant context at the Web edge,
// never chosen freely.
public sealed record SetTenantNotificationDefaultsCommand(
    TenantId TenantId,
    bool OperationalEnabled,
    bool EmailEnabledByDefault,
    bool TelegramEnabledByDefault);

public sealed class SetTenantNotificationDefaultsHandler
{
    private readonly ITenantNotificationDefaultsRepository _repository;

    public SetTenantNotificationDefaultsHandler(ITenantNotificationDefaultsRepository repository)
        => _repository = repository;

    public async Task<TenantNotificationDefaultsDto> HandleAsync(
        SetTenantNotificationDefaultsCommand command, CancellationToken cancellationToken)
    {
        var existing = await _repository.FindAsync(command.TenantId, cancellationToken).ConfigureAwait(false);

        if (existing is not null)
        {
            existing.Update(
                command.OperationalEnabled, command.EmailEnabledByDefault, command.TelegramEnabledByDefault);
        }
        else
        {
            existing = TenantNotificationDefaults.Create(
                command.TenantId, command.OperationalEnabled,
                command.EmailEnabledByDefault, command.TelegramEnabledByDefault);
            await _repository.AddAsync(existing, cancellationToken).ConfigureAwait(false);
        }

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return TenantNotificationDefaultsDto.From(existing);
    }
}
