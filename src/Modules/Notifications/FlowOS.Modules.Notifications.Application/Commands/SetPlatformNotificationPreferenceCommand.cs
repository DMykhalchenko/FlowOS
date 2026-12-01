// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Commands;

// The twin of SetNotificationPreferenceCommand for a notification addressed to a PERSON (#2678).
//
// Deliberately a separate command rather than a TenantId the handler quietly ignores for `actor:` refs.
// An ignored field is a lie the compiler will not catch, and every caller would go on passing a tenant
// that means nothing — which is the exact confusion this issue is about.
public sealed record SetPlatformNotificationPreferenceCommand(
    PlatformActorId ActorId,
    string NotificationType,
    NotificationChannel Channel,
    bool IsEnabled,
    bool IsMandatory);

public sealed class SetPlatformNotificationPreferenceHandler
{
    private readonly IPlatformNotificationPreferenceRepository _repository;

    public SetPlatformNotificationPreferenceHandler(IPlatformNotificationPreferenceRepository repository)
        => _repository = repository;

    public async Task<NotificationPreferenceDto> HandleAsync(
        SetPlatformNotificationPreferenceCommand command, CancellationToken cancellationToken)
    {
        // A Transactional type is always-on by definition (NotificationTaxonomy): the caller's flag can only
        // add a restriction, never lift this one. AUD-NOTI-002.
        // D52-X26 (#11364) — except the PUSH: any type can be switched off for the phone, and its other channels stay on (RequestNotificationHandler honours the same exception).
        var isMandatory = command.IsMandatory
            || (command.Channel is not NotificationChannel.WebPush && !NotificationTaxonomy.Classify(command.NotificationType).IsOptOutable);

        var existing = await _repository.FindAsync(
            command.ActorId, command.NotificationType, command.Channel, cancellationToken).ConfigureAwait(false);

        if (existing is not null)
        {
            existing.SetPreference(command.IsEnabled, isMandatory);
        }
        else
        {
            existing = PlatformNotificationPreference.Create(
                command.ActorId, command.NotificationType, command.Channel,
                command.IsEnabled, isMandatory);

            await _repository.AddAsync(existing, cancellationToken).ConfigureAwait(false);
        }

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return NotificationPreferenceDto.From(existing);
    }
}
