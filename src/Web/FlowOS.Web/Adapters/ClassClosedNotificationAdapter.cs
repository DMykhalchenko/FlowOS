// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.CRM;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Adapters;

// #3145 — requests the class-closed notification for each participant. Lives in the Web host because it
// is the only layer that may see Attendance and Notifications at once (#1904), the same shape as
// SealedVisitConsumptionAdapter (#3120).
//
// #3164 — and for a CONFIRMED BOOKER WHO NEVER GOT A PART. An auto-opened class (#3142) that times out
// seals with only a Host part and no student parts, so a student who booked and attended but never
// checked in is invisible to ParticipantActorIds — yet they are exactly who the closing form's
// JoinBySelfAttest path (#3155/#3144) exists for. Resolving booker → actor is a Booking×CRM composition,
// so it lives here, and mirrors SealedVisitConsumptionAdapter's resolution (same Web-client seams, same
// erased/unlinked handling).
internal sealed class ClassClosedNotificationAdapter : IClassClosedNotificationPort
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ClassClosedNotificationAdapter> _logger;

    // A fresh child scope per call (ADR-0014): the host seal runs on a Blazor circuit and the timeout seal
    // on a background service, so resolving the notification handler from a fresh scope keeps this off any
    // shared DbContext either way.
    public ClassClosedNotificationAdapter(
        IServiceScopeFactory scopeFactory, ILogger<ClassClosedNotificationAdapter> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task NotifyClosedAsync(
        TenantId? tenantId, Guid occurrenceId, Guid slotId, IReadOnlyList<Guid> participantActorIds,
        IReadOnlyList<Guid> presentActorIds, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        // Parts plus the slot's confirmed bookers, de-duplicated: a booker who WAS marked present is both a
        // part-holder and a confirmed booker, and must be prompted once. The net-new recipients after the
        // union are the no-part bookers — exactly the people #3164 exists to reach.
        // DEC-366 — a class with no studio has no studio roster: its bookers are the venue-less bookings of the slot, whose subject IS the person.
        var bookerActorIds = tenantId is { } studio
            ? await ResolveConfirmedBookerActorIdsAsync(sp, studio, slotId, cancellationToken).ConfigureAwait(false)
            : await ResolveStudioLessBookerActorIdsAsync(sp, slotId, cancellationToken).ConfigureAwait(false);
        var recipients = participantActorIds.Concat(bookerActorIds).Distinct().ToList();
        if (recipients.Count == 0)
            return;

        // #6849 — the closing form exists to move trust toward whoever else was there, so a recipient with no
        // Present co-participant (a teacher alone at their own class) is not prompted: the page would have
        // nothing to offer. Per recipient, because a booker who was present is not their own co-participant.
        recipients = recipients.Where(r => presentActorIds.Any(p => p != r)).ToList();
        if (recipients.Count == 0)
            return;

        var request = sp.GetRequiredService<RequestNotificationHandler>();
        // #5599 — the destination this notification always had and never carried: the trust step
        // it exists to route the reader into (page-canon's whole reason for a per-notification link,
        // AGENTS.md → Required Content Contract). Not a placeholder substituted into body text (this
        // key has no `.Body.Templated`), so it lives only in Parameters for NotificationTarget.Resolve.
        var parameters = new Dictionary<string, string> { [NotificationParameterKeys.TargetRoute] = $"/me/close/{occurrenceId}" };

        // D52-T1: the row of «Події» is «{назва заняття} завершено», so the name goes with the notification.
        if (await ResolveClassNameAsync(sp, slotId, cancellationToken).ConfigureAwait(false) is { Length: > 0 } className)
            parameters["ClassName"] = className;

        // D42-W3 / D42-K-E2 — a class with no studio speaks in its teacher's name (the host part of its occurrence IS the teacher).
        if (tenantId is null)
            StudioLessSender.Parameters(await ResolveTeacherNameAsync(sp, occurrenceId, cancellationToken).ConfigureAwait(false), parameters);

        foreach (var actorId in recipients)
        {
            try
            {
                // Email, addressed to the PERSON's own account (actor:<id>) — where /me/close lives; Telegram
                // refuses any recipient that is not a studio's client (#2671), and a participant here is a
                // human, not a client row. Correlation = the occurrence, so a re-seal or repeat timeout sweep
                // collides with the row the first attempt wrote (RequestNotification's unique index) rather
                // than re-notifying — the same idempotency BookingConfirmedNotificationHandler relies on.
                await request.HandleAsync(
                    new RequestNotificationCommand(
                        tenantId,
                        NotificationChannel.Email,
                        "attendance.class.closed",
                        $"actor:{actorId}",
                        occurrenceId.ToString(),
                        parameters),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
            {
                // Already prompted for this occurrence — the correct outcome of a re-seal, not an error.
            }
            // #2708 — any OTHER domain rejection is permanent for this participant (the channel is not
            // configured, the recipient names nobody, a rule refuses): logged and skipped, never bubbled to
            // fail the already-durable seal. Same shape as BookingConfirmedNotificationHandler.
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                _logger.LogWarning(
                    ex, "Class-closed notification refused for actor {ActorId} on occurrence {OccurrenceId}.",
                    actorId, occurrenceId);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The seal is already durable; one participant's notification failing must not fail it, nor
                // stop the others. Logged, not swallowed silently — a class nobody was told closed about is a
                // real thing to see.
                _logger.LogWarning(
                    ex, "Class-closed notification failed for actor {ActorId} on occurrence {OccurrenceId}.",
                    actorId, occurrenceId);
            }
        }
    }

    // DEC-366 — the actors of a venue-less slot's CONFIRMED bookings. The subject of such a booking is the person (BookingSubject.OfActor), so there is no
    // CRM client to resolve through; the same best-effort rule applies: the seal is durable, a failed read degrades to prompting the parts only.
    private async Task<IReadOnlyList<Guid>> ResolveStudioLessBookerActorIdsAsync(
        IServiceProvider sp, Guid slotId, CancellationToken cancellationToken)
    {
        try
        {
            var bookings = await sp.GetRequiredService<GetBookingsForSlotsQueryHandler>()
                .HandleAsync(new GetBookingsForSlotsQuery([slotId]), cancellationToken).ConfigureAwait(false);

            return [.. bookings
                .Where(b => b.SubjectKind == BookingSubjectKind.PlatformActor
                    && string.Equals(b.Status, nameof(BookingStatus.Confirmed), StringComparison.Ordinal))
                .Select(b => b.SubjectId)];
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(
                ex, "Could not resolve the confirmed bookers of studio-less slot {SlotId}; prompting parts only.", slotId);
            return [];
        }
    }

    private async Task<string?> ResolveClassNameAsync(IServiceProvider sp, Guid slotId, CancellationToken cancellationToken)
    {
        try
        {
            var slot = await sp.GetRequiredService<FlowOS.Modules.Scheduling.Application.Queries.IScheduleSlotRepository>()
                .FindByIdAsync(new FlowOS.Modules.Scheduling.Domain.ValueObjects.ScheduleSlotId(slotId), cancellationToken).ConfigureAwait(false);
            return slot?.Title;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Could not resolve the class name of slot {SlotId}; the row says only that a class ended.", slotId);
            return null;
        }
    }

    private async Task<string?> ResolveTeacherNameAsync(IServiceProvider sp, Guid occurrenceId, CancellationToken cancellationToken)
    {
        try
        {
            var occurrence = await sp.GetRequiredService<IActOccurrenceRepository>()
                .FindAsync(new ActOccurrenceId(occurrenceId), tenantId: null, cancellationToken).ConfigureAwait(false);
            var host = occurrence?.Parts.FirstOrDefault(p => p.Role == ActRole.Host)?.Subject;

            return host is { } teacher
                ? await sp.GetRequiredService<IStudioLessSenderNameResolver>()
                    .ResolveAsync(new PlatformActorId(teacher.Opaque), cancellationToken).ConfigureAwait(false)
                : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Could not resolve the teacher's name for occurrence {OccurrenceId}; the sender falls back.", occurrenceId);
            return null;
        }
    }

    // #3164 — the actors of the slot's CONFIRMED bookers. A booking carries a CRM ClientId, so the chain is
    // slot → confirmed bookings → clients → LinkedActorId (ADR-0016). An erased client (GDPR) is not a
    // person to prompt, and a studio-held client with no linked account has no actor to email and no
    // /me/close to reach — both dropped. Mirrors SealedVisitConsumptionAdapter's forward resolution.
    //
    // Best-effort: the seal is already durable, so a failure to resolve bookers degrades to prompting only
    // the parts — it never fails the close, exactly as an individual notification failure does not.
    private async Task<IReadOnlyList<Guid>> ResolveConfirmedBookerActorIdsAsync(
        IServiceProvider sp, TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
    {
        try
        {
            var bookings = await sp.GetRequiredService<IBookingAdminClient>()
                .GetSlotBookingsAsync(tenantId, slotId, cancellationToken).ConfigureAwait(false);
            var crm = sp.GetRequiredService<ICrmAdminClient>();

            var actorIds = new List<Guid>();
            foreach (var booking in bookings)
            {
                if (!string.Equals(booking.Status, nameof(BookingStatus.Confirmed), StringComparison.Ordinal))
                    continue;

                // #12681 — a student's own booking (a teacher's class in a rented hall, #7480) names their account itself; BookingDto.ClientId
                // throws for it, and the catch below then dropped EVERY booker of the class.
                if (booking.SubjectKind == BookingSubjectKind.PlatformActor)
                {
                    actorIds.Add(booking.SubjectId);
                    continue;
                }

                var client = await crm.GetClientAsync(tenantId, booking.ClientId, cancellationToken).ConfigureAwait(false);
                if (client is { IsErased: true })
                    continue;
                if (client?.LinkedActorId is { } actorId)
                    actorIds.Add(actorId);
            }

            return actorIds;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(
                ex, "Could not resolve confirmed bookers for slot {SlotId}; prompting parts only.", slotId);
            return [];
        }
    }
}
