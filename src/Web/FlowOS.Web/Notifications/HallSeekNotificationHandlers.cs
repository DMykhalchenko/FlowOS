// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Leasing.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Web.Localization;
using FlowOS.Web.Telegram;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Notifications;

// «Шукаю зал» (D52-X63u, #12320 layer 9): the push, the e-mail and the Telegram of the two things a teacher is told about a hall — that a fitting one exists (once per request) and that a host offered one.
// Both keys sit on ONE switch, «Зали, які ви шукали»; a channel the person muted or the platform has not configured refuses the request and is skipped, so the switch needs nothing here. The flag is asked at
// delivery too: an event raised just before it was switched off tells nobody.
internal abstract class HallSeekNotificationHandler<TEvent>(
    IServiceProvider services,
    RequestNotificationHandler request,
    IStringLocalizer<SharedResource> localizer,
    IReleaseFlagGate releases) : IOutboxEventHandler
{
    // Declared by each handler as a literal typeof(...): the architecture censuses read the event a handler consumes from its source.
    public abstract string EventType { get; }

    protected abstract string TemplateKey { get; }

    // The teacher and the id the notification is keyed by: a redelivery collides with the row the first attempt wrote and is refused as a duplicate.
    protected abstract (PlatformActorId Teacher, Guid Correlation) Facts(TEvent domainEvent);

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        if (!releases.IsEnabled(ReleaseFlags.LeasingSeekHall))
            return;

        var domainEvent = JsonSerializer.Deserialize<TEvent>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");
        var (teacher, correlation) = Facts(domainEvent);

        var parameters = new Dictionary<string, string> { [NotificationParameterKeys.TargetRoute] = "/me/feed" };
        var pushed = new Dictionary<string, string>(parameters)
        {
            [NotificationParameterKeys.PushTitle] = localizer[$"Email.{TemplateKey}.Subject"].Value,
            [NotificationParameterKeys.PushBody] = localizer[$"Push.{TemplateKey}.Body"].Value,
        };

        var channels = new List<NotificationChannel> { NotificationChannel.Email };
        if (await NotificationRecipientReach.DeliverablePlatformTelegramChatAsync(
                teacher, services.GetRequiredService<IPlatformTelegramBindingRepository>(),
                services.GetService<IPlatformTelegramBotSender>()?.IsConfigured ?? false, cancellationToken).ConfigureAwait(false) is not null)
            channels.Add(NotificationChannel.Telegram);
        if ((await services.GetRequiredService<IPushSubscriptionRepository>().GetByActorAsync(teacher, cancellationToken).ConfigureAwait(false)).Count > 0)
            channels.Add(NotificationChannel.WebPush);

        foreach (var channel in channels)
        {
            try
            {
                await request.HandleAsync(
                    new RequestNotificationCommand(
                        null, channel, TemplateKey, RecipientRef.ForActor(teacher.Value).ToString(), correlation.ToString(),
                        channel is NotificationChannel.WebPush ? pushed : parameters,
                        IsRequeue: message.WasRequeued),
                    cancellationToken).ConfigureAwait(false);
            }
            // A redelivery, or a channel the person muted or the platform has not configured.
            catch (InvalidOperationException ex) when (ex.Message is DomainErrorCodes.Notification.DuplicateRequest or DomainErrorCodes.Notification.ChannelNotConfigured)
            {
            }
        }
    }
}

// A hall fitting the request exists: told once per request, keyed by the notice (D52-X63u).
internal sealed class HallSeekHallAvailableNotificationHandler(
    IServiceProvider services, RequestNotificationHandler request, IStringLocalizer<SharedResource> localizer, IReleaseFlagGate releases)
    : HallSeekNotificationHandler<HallSeekHallAvailable>(services, request, localizer, releases)
{
    public const string Key = FlowOS.Modules.Notifications.Domain.Taxonomy.PushSettingsCatalog.HallSeekKey;

    public override string EventType => typeof(HallSeekHallAvailable).FullName!;

    protected override string TemplateKey => Key;

    protected override (PlatformActorId Teacher, Guid Correlation) Facts(HallSeekHallAvailable e) => (e.TeacherActorId, e.NoticeId.Value);
}

// A host offered a hall: every offer is told, keyed by the offer; the «Потребує дії» row is the other half and stays when the switch is off.
internal sealed class HallSeekOfferMadeNotificationHandler(
    IServiceProvider services, RequestNotificationHandler request, IStringLocalizer<SharedResource> localizer, IReleaseFlagGate releases)
    : HallSeekNotificationHandler<HallSeekOfferMade>(services, request, localizer, releases)
{
    public const string Key = FlowOS.Modules.Notifications.Domain.Taxonomy.PushSettingsCatalog.HallSeekOfferKey;

    public override string EventType => typeof(HallSeekOfferMade).FullName!;

    protected override string TemplateKey => Key;

    protected override (PlatformActorId Teacher, Guid Correlation) Facts(HallSeekOfferMade e) => (e.TeacherActorId, e.OfferId.Value);
}
