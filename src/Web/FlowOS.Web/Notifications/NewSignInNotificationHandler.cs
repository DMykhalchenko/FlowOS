// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Localization;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Notifications;

// #12717 / DEC-337 item 5 (owner, 12 Dec 2026) — the person is told that their account was signed in to from a device with no known-device mark. By e-mail when the account has a
// CONFIRMED address (the letter is the notice they cannot miss); otherwise in «Вхідні» and, when they have a device for it, by push. One channel family, never both: a person with an
// e-mail is not also pushed. Addressed to the actor under the platform (a person, not a studio), correlated on the outbox message id so an at-least-once replay collapses into one
// notice. The text names the device («браузер · система»), the moment and the way — never an address or a place (the table keeps neither).
internal sealed class NewSignInNotificationHandler(
    RequestNotificationHandler requestNotification,
    UserManager<FlowOSUser> users,
    IPushSubscriptionRepository pushSubscriptions,
    StudioTime studioTime,
    IStringLocalizer<SharedResource> localizer,
    ILogger<NewSignInNotificationHandler> logger) : IOutboxEventHandler
{
    public const string TemplateKey = "account.new_sign_in";

    // The security section of the account settings — where a person looks at what is signed in (and, from #7626, ends the others).
    public const string SecurityRoute = "/me/settings?active=security";

    public string EventType => typeof(NewSignInDetected).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var detected = JsonSerializer.Deserialize<Payload>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");
        if (detected.ActorId is null)
            throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        var actorId = new PlatformActorId(detected.ActorId.Value);
        var address = await AccountEmail.ConfirmedAsync(users, actorId.Value).ConfigureAwait(false);

        var parameters = Parameters(detected);
        if (!string.IsNullOrWhiteSpace(address))
        {
            parameters["DeliveredTo"] = address;
            await RequestAsync(NotificationChannel.Email, actorId, parameters, message, cancellationToken).ConfigureAwait(false);
            return;
        }

        await RequestAsync(NotificationChannel.InApp, actorId, parameters, message, cancellationToken).ConfigureAwait(false);

        if ((await pushSubscriptions.GetByActorAsync(actorId, cancellationToken).ConfigureAwait(false)).Count > 0)
            await RequestAsync(NotificationChannel.WebPush, actorId, parameters, message, cancellationToken).ConfigureAwait(false);
    }

    private Dictionary<string, string> Parameters(Payload detected)
    {
        using var culture = NotificationCulture.Render();
        var device = string.IsNullOrWhiteSpace(detected.DeviceLabel) ? localizer["Notifications.SignIn.UnknownDevice"].Value : detected.DeviceLabel.Trim();
        return new Dictionary<string, string>
        {
            [NotificationParameterKeys.TargetRoute] = SecurityRoute,
            ["Device"] = device,
            ["When"] = studioTime.ToDisplay(detected.OccurredAt).ToString("d MMMM, HH:mm", NotificationCulture.Of()),
            ["Way"] = localizer[$"Notifications.SignIn.Way.{detected.Way}"].Value,
        };
    }

    private async Task RequestAsync(
        NotificationChannel channel, PlatformActorId actorId, Dictionary<string, string> parameters, OutboxMessage message, CancellationToken cancellationToken)
    {
        try
        {
            await requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    TenantId.Platform, channel, TemplateKey, RecipientRef.ForActor(actorId.Value).ToString(), message.Id.ToString(), parameters, IsRequeue: message.WasRequeued),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
        {
            // At-least-once delivery: the person already has this notice on this channel.
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // A domain refusal is permanent for this event; bubbling it would jam the outbox row's retries for ever.
            logger.LogWarning("The {TemplateKey} notification on {Channel} was refused for outbox message {OutboxId}: {Code}. Not retried.", TemplateKey, channel, message.Id, ex.Message);
        }
    }

    private sealed record Payload(GuidValue? ActorId, string? DeviceLabel, SignInWay Way, DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}
