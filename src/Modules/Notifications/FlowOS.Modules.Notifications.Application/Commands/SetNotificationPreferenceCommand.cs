// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Commands;

public sealed record SetNotificationPreferenceCommand(
    TenantId TenantId,
    string RecipientId,
    string NotificationType,
    NotificationChannel Channel,
    bool IsEnabled,
    bool IsMandatory);

public sealed class SetNotificationPreferenceHandler
{
    private readonly INotificationPreferenceRepository _repository;

    public SetNotificationPreferenceHandler(INotificationPreferenceRepository repository)
        => _repository = repository;

    public async Task<NotificationPreferenceDto> HandleAsync(
        SetNotificationPreferenceCommand command, CancellationToken cancellationToken)
    {
        // A Transactional type is always-on by definition (NotificationTaxonomy): the caller's flag can only
        // add a restriction, never lift this one. AUD-NOTI-002.
        var isMandatory = command.IsMandatory || !NotificationTaxonomy.Classify(command.NotificationType).IsOptOutable;

        var existing = await _repository.FindAsync(
            command.TenantId, command.RecipientId, command.NotificationType,
            command.Channel, cancellationToken).ConfigureAwait(false);

        if (existing is not null)
        {
            existing.SetPreference(command.IsEnabled, isMandatory);
        }
        else
        {
            existing = NotificationPreference.Create(
                command.TenantId, command.RecipientId, command.NotificationType,
                command.Channel, command.IsEnabled, isMandatory);

            await _repository.AddAsync(existing, cancellationToken).ConfigureAwait(false);
        }

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return NotificationPreferenceDto.From(existing);
    }
}
