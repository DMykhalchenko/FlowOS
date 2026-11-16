// SPDX-License-Identifier: Apache-2.0
using System.Collections.Immutable;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Commands;

// DEC-265 (D22-R1…R5) — the one dispatcher: a matter of a class of urgency in, the requests of its channels out. Until it, the channel was chosen
// by the reachability of the recipient and each handler kept its own list.
//
// `External` is what the caller knows and this module may not (it cannot reference Telegram or Messenger): the channels, other than push, that can
// reach the person, in the order the caller prefers. Whether a person has a push device is this module's own fact and is read here.
public sealed record DispatchByUrgencyCommand(
    TenantId? TenantId,
    UrgencyClass Urgency,
    string TemplateKey,
    string RecipientRef,
    string CorrelationKey,
    IReadOnlyDictionary<string, string> Parameters,
    IReadOnlyList<NotificationChannel> External);

public sealed record DispatchByUrgencyResult(IReadOnlyList<NotificationChannel> Requested, UrgencyClass Urgency);

public sealed class DispatchByUrgencyHandler
{
    private readonly RequestNotificationHandler _request;
    private readonly IPushSubscriptionRepository _pushSubscriptions;

    public DispatchByUrgencyHandler(RequestNotificationHandler request, IPushSubscriptionRepository pushSubscriptions)
    {
        _request = request;
        _pushSubscriptions = pushSubscriptions;
    }

    public async Task<DispatchByUrgencyResult> HandleAsync(DispatchByUrgencyCommand command, CancellationToken cancellationToken)
    {
        if (!RecipientRef.TryParse(command.RecipientRef, out var recipient))
            throw new InvalidOperationException(DomainErrorCodes.Notification.InvalidRecipientRef);

        // A push reaches a PERSON's devices, so only an `actor:` recipient can have one.
        var hasPush = recipient.IsActor
            && (await _pushSubscriptions.GetByActorAsync(new PlatformActorId(recipient.Id), cancellationToken).ConfigureAwait(false)).Count > 0;

        var plan = ChannelRouting.Plan(command.Urgency, command.TemplateKey, hasPush, command.External);
        var requested = new List<NotificationChannel>();

        foreach (var channel in plan.Always)
            if (await TryRequestAsync(command, channel, fallbackOf: null, cancellationToken).ConfigureAwait(false))
                requested.Add(channel);

        // The first channel of the chain that accepts the request wins; a person who muted a channel is passed over to the next.
        foreach (var channel in plan.FirstOf)
        {
            if (!await TryRequestAsync(command, channel, fallbackOf: null, cancellationToken).ConfigureAwait(false))
                continue;

            requested.Add(channel);

            // D22-R4 — a push can be accepted and still not arrive (the device is gone, the service refuses), so the next channel is queued
            // behind it as its fallback; the worker of that channel sends it only if the push was not delivered.
            if (channel is NotificationChannel.WebPush && plan.FallbackChannel is { } fallback
                && await TryRequestAsync(command, fallback, NotificationChannel.WebPush, cancellationToken).ConfigureAwait(false))
                requested.Add(fallback);

            break;
        }

        return new DispatchByUrgencyResult(requested, command.Urgency);
    }

    // true when the request was accepted. A repeat (already requested for this matter) and a channel the person muted are both an ordinary "no" here,
    // so the caller's re-sweep and a person's preference never surface as errors.
    private async Task<bool> TryRequestAsync(DispatchByUrgencyCommand command, NotificationChannel channel, NotificationChannel? fallbackOf, CancellationToken cancellationToken)
    {
        var parameters = fallbackOf is { } first
            ? command.Parameters.ToImmutableDictionary().SetItem(NotificationParameterKeys.FallbackOf, first.ToString())
            : command.Parameters;
        try
        {
            await _request.HandleAsync(
                new RequestNotificationCommand(command.TenantId, channel, command.TemplateKey, command.RecipientRef, command.CorrelationKey, parameters),
                cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (InvalidOperationException ex) when (ex.Message is DomainErrorCodes.Notification.DuplicateRequest or DomainErrorCodes.Notification.ChannelNotConfigured)
        {
            return false;
        }
    }
}
