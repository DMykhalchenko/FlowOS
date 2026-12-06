// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Web.Telegram;
using FlowOS.Web.Localization;
using FlowOS.Web.Relationships;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Notifications;

/// <summary>
/// D52-X63q (#12147, board SeekMatchEmail) — the e-mail and the Telegram of a match notice: one message per notice, its classes as rows of one table.
/// The flag is asked by the sweep that raised the event.
/// </summary>
internal sealed class SeekMatchNotificationHandler(
    IServiceProvider services,
    RequestNotificationHandler request,
    IStringLocalizer<SharedResource> localizer,
    TimeProvider clock) : IOutboxEventHandler
{
    public const string TemplateKey = "seek.match";

    public string EventType => typeof(SeekMatchFound).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var found = JsonSerializer.Deserialize<Payload>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        var student = PlatformActorId.From(found.StudentId.Value);
        var classes = (await FreeOfferedClasses.ReadAsync(services, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false))
            .ToDictionary(c => c.Slot.SlotId);
        // A class gone or filled by the time the event is delivered is not named.
        var told = found.Items.Where(i => classes.ContainsKey(i.SlotId)).ToList();
        if (told.Count == 0)
            return;

        var weekly = (await services.GetRequiredService<ISlotOfferReader>().GetAsync([.. told.Select(i => i.SlotId)], cancellationToken).ConfigureAwait(false))
            .Where(o => o.Weekly).Select(o => o.SlotId).ToHashSet();
        var parameters = await ParametersAsync(told, classes, weekly, cancellationToken).ConfigureAwait(false);

        var channels = new List<NotificationChannel> { NotificationChannel.Email };
        if (await NotificationRecipientReach.DeliverablePlatformTelegramChatAsync(
                student, services.GetRequiredService<IPlatformTelegramBindingRepository>(),
                services.GetService<IPlatformTelegramBotSender>()?.IsConfigured ?? false, cancellationToken).ConfigureAwait(false) is not null)
            channels.Add(NotificationChannel.Telegram);

        var pushed = new Dictionary<string, string>(parameters)
        {
            [NotificationParameterKeys.PushTitle] = localizer["Email.seek.match.Subject"].Value,
            [NotificationParameterKeys.PushBody] = $"{parameters["SeekClass1"]} · {parameters["SeekWhen1"]}",
        };
        if ((await services.GetRequiredService<IPushSubscriptionRepository>().GetByActorAsync(student, cancellationToken).ConfigureAwait(false)).Count > 0)
            channels.Add(NotificationChannel.WebPush);

        foreach (var channel in channels)
        {
            try
            {
                await request.HandleAsync(
                    new RequestNotificationCommand(
                        null, channel, TemplateKey, RecipientRef.ForActor(student.Value).ToString(), found.NoticeId.Value.ToString(),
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

    private async Task<Dictionary<string, string>> ParametersAsync(
        IReadOnlyList<ItemPayload> told, IReadOnlyDictionary<Guid, FreeOfferedClass> classes, IReadOnlySet<Guid> weekly, CancellationToken cancellationToken)
    {
        using var culture = NotificationCulture.Render();
        var tenants = services.GetRequiredService<ITenantRepository>();
        var parameters = new Dictionary<string, string>();

        for (var index = 0; index < told.Count; index++)
        {
            var offered = classes[told[index].SlotId];
            var slot = offered.Slot;
            var tenant = slot.TenantId is { } id ? await tenants.FindAsync(new TenantId(id), cancellationToken).ConfigureAwait(false) : null;
            // «Простір Дихання · Поділ»: the district is named when the space keeps one of its city's.
            var district = services.GetRequiredService<ICityReference>().TryResolveLocality(tenant?.AddressLocality, out var city)
                ? city.Districts.FirstOrDefault(d => d.Slug == tenant!.AddressDistrict)?.NameUk
                : null;
            var space = district is null ? tenant?.Name : $"{tenant!.Name} · {district}";
            var row = (index + 1).ToString(CultureInfo.InvariantCulture);

            parameters["SeekClass" + row] = string.IsNullOrWhiteSpace(slot.InstructorDisplayName) ? slot.Title : $"{slot.Title} · {slot.InstructorDisplayName}";
            var when = offered.LocalStart.ToString("ddd, d MMMM · HH:mm", CultureInfo.CurrentUICulture);
            // Board SeekMatchEmail: a weekly series says so after the time.
            parameters["SeekWhen" + row] = weekly.Contains(slot.SlotId) ? $"{when} · {localizer["Email.seek.match.Weekly"].Value}" : when;
            if (!string.IsNullOrWhiteSpace(space))
                parameters["SeekWhere" + row] = space;
            parameters["SeekPlaces" + row] = localizer["Email.seek.match.PlacesFree"].Value;

            if (index == 0)
            {
                // The subject's matter (EmailLetterSubject) and the Telegram line name the nearest class.
                parameters["ClassName"] = slot.Title;
                parameters["When"] = offered.LocalStart.ToString("ddd HH:mm", CultureInfo.CurrentUICulture);
                parameters[NotificationParameterKeys.TargetRoute] = NotificationTarget.ForEvent(slot.SlotId);
            }
        }

        var answered = await services.GetRequiredService<ISessionInterestRequestRepository>().FindAsync(FlowOS.Modules.Relationships.Domain.ValueObjects.SessionInterestRequestId.From(told[0].Request.Value), cancellationToken).ConfigureAwait(false);
        if (answered is not null)
        {
            // The request belongs to no space, so its last day is read on the platform's default clock, not on UTC's.
            var zone = TimeZoneInfo.TryFindSystemTimeZoneById(Tenant.DefaultTimeZoneId, out var local) ? local : TimeZoneInfo.Utc;
            parameters["ValidUntil"] = TimeZoneInfo.ConvertTime(answered.ExpiresAtUtc, zone).ToString("d MMMM", CultureInfo.CurrentUICulture);
            if (answered.Discipline is { } discipline)
                parameters["Searched"] = DisciplineDisplayName
                    .Resolve(discipline, services.GetRequiredService<IDisciplineTaxonomyReader>().GetAll())
                    .ToLower(CultureInfo.CurrentUICulture);
        }

        return parameters;
    }

    private sealed record Payload(GuidValue NoticeId, GuidValue StudentId, IReadOnlyList<ItemPayload> Items);

    private sealed record ItemPayload(GuidValue Request, Guid Offer, Guid SlotId);

    private sealed record GuidValue(Guid Value);
}
