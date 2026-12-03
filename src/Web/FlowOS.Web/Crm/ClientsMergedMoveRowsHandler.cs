// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.CRM.Domain.Events;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Shop.Application.Commands;
using AttendanceClientId = FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSubject = FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubject;
using MembershipClientId = FlowOS.Modules.Memberships.Domain.ValueObjects.MembershipClientId;
using ShopClientId = FlowOS.Modules.Shop.Domain.ValueObjects.ShopClientId;

namespace FlowOS.Web.Crm;

// #7486 / DEC-277 item 5 — the host merged two clients of a space (CRM ClientsMerged): every row the other modules hold for the retired client
// moves onto the survivor. Lives in the composition root because none of these modules may reference CRM. Layer 3a is Booking, Attendance and
// Memberships; Payments joined in layer 3b, Shop and LearningPaths in 3c, Notifications in 3e, Gamification in 3d, the waitlist in #12078.
//
// Each module's step is re-runnable (it reads the retired client's rows fresh), so a failure part-way is finished by the redelivery of the
// same outbox row — at-least-once, ADR-0015 — and the steps share no transaction on purpose. The CRM record is already a tombstone by
// the time this runs, and it is NOT raised as ClientDataErased, so no erasure consumer can delete a row before it has moved.
public sealed class ClientsMergedMoveRowsHandler : IOutboxEventHandler
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ClientsMergedMoveRowsHandler> _logger;

    public ClientsMergedMoveRowsHandler(IServiceScopeFactory scopeFactory, ILogger<ClientsMergedMoveRowsHandler> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public string EventType => typeof(ClientsMerged).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<ClientsMergedPayload>(message.Payload);

        // An unreadable merge must be loud: skipping it would leave a person's bookings and memberships on a record that no longer exists.
        if (payload?.TenantId is null || payload.SurvivorClientId is null || payload.RetiredClientId is null)
            throw new InvalidOperationException("outbox.clients_merged_unreadable");

        var tenant = new TenantId(payload.TenantId.Value);
        var survivor = payload.SurvivorClientId.Value;
        var retired = payload.RetiredClientId.Value;

        using var scope = _scopeFactory.CreateScope();
        var sp = scope.ServiceProvider;

        var bookings = await sp.GetRequiredService<MoveBookingsOnClientsMergedHandler>()
            .HandleAsync(new MoveBookingsOnClientsMergedCommand(tenant, new BookingClientId(survivor), new BookingClientId(retired)), cancellationToken)
            .ConfigureAwait(false);
        foreach (var kept in bookings.Kept)
        {
            _logger.LogWarning(
                "Booking {BookingId} of merged-away client {RetiredClientId} stays on it: client {SurvivorClientId} already holds an active booking for the same slot.",
                kept, retired, survivor);
        }

        // A kept booking is one the survivor also holds for the class: one of the two is cancelled as the duplicate, and the bookings step then runs AGAIN so a retired
        // booking that now has the slot to itself moves too (layer 8b).
        if (bookings.Kept.Count > 0)
        {
            var resolved = await sp.GetRequiredService<MergedDuplicateBookingResolver>()
                .ResolveAsync(tenant, new BookingClientId(survivor), bookings.Kept, cancellationToken)
                .ConfigureAwait(false);
            if (resolved.Cancelled > 0)
            {
                var again = await sp.GetRequiredService<MoveBookingsOnClientsMergedHandler>()
                    .HandleAsync(new MoveBookingsOnClientsMergedCommand(tenant, new BookingClientId(survivor), new BookingClientId(retired)), cancellationToken)
                    .ConfigureAwait(false);
                bookings = new MoveBookingsOnClientsMergedResult(bookings.Moved + again.Moved, again.Kept);
            }

            _logger.LogInformation(
                "Merge of {RetiredClientId} into {SurvivorClientId}: {Cancelled} duplicate booking(s) cancelled, {DoublePaid} class(es) paid twice.",
                retired, survivor, resolved.Cancelled, resolved.DoublePaid.Count);
        }

        // #12078 — AFTER the bookings, so «the survivor already holds this class» counts the bookings that just moved.
        var waitlist = await sp.GetRequiredService<MoveWaitlistEntriesOnMergeHandler>()
            .ForClientsAsync(tenant, new BookingClientId(survivor), new BookingClientId(retired), cancellationToken)
            .ConfigureAwait(false);
        await FlowOS.Web.Booking.WaitlistSeatOfferer.OfferMergeFreedAsync(
            sp, waitlist.Freed, BookingSubject.OfClient(new BookingClientId(retired)), BookingSubject.OfClient(new BookingClientId(survivor)), _logger, cancellationToken).ConfigureAwait(false);

        var parts = await sp.GetRequiredService<ReassignAttendanceParticipantsOnClientsMergedHandler>()
            .HandleAsync(new ReassignAttendanceParticipantsOnClientsMergedCommand(tenant, new AttendanceClientId(survivor), new AttendanceClientId(retired)), cancellationToken)
            .ConfigureAwait(false);

        var memberships = await sp.GetRequiredService<MoveMembershipsOnClientsMergedHandler>()
            .HandleAsync(new MoveMembershipsOnClientsMergedCommand(tenant, new MembershipClientId(survivor), new MembershipClientId(retired)), cancellationToken)
            .ConfigureAwait(false);

        // #12079 — the survivor's payer id, so the moved rows sit under the id its own rows and every reader use (its account when linked).
        var survivorPayer = await sp.GetRequiredService<FlowOS.Web.Payments.IPaymentPayerResolver>()
            .ResolveFromCrmClientAsync(tenant, survivor, cancellationToken)
            .ConfigureAwait(false);
        var payments = await sp.GetRequiredService<RepointPaymentRecordsOnClientsMergedHandler>()
            .HandleAsync(new RepointPaymentRecordsOnClientsMergedCommand(tenant, survivor, retired, survivorPayer), cancellationToken)
            .ConfigureAwait(false);

        var shopOrders = await sp.GetRequiredService<MoveShopOrdersOnClientsMergedHandler>()
            .HandleAsync(new MoveShopOrdersOnClientsMergedCommand(tenant, new ShopClientId(survivor), new ShopClientId(retired)), cancellationToken)
            .ConfigureAwait(false);

        // BEFORE the enrolments: a duplicate enrolment is withdrawn there, and the consumer of that withdrawal gives back the points under the retired client — they
        // must already be the survivor's (MoveEnrollmentsOnClientsMergedHandler).
        var gamification = await sp.GetRequiredService<MoveGamificationOnClientsMergedHandler>()
            .HandleAsync(new MoveGamificationOnClientsMergedCommand(tenant, survivor, retired), cancellationToken)
            .ConfigureAwait(false);

        var enrollments = await sp.GetRequiredService<MoveEnrollmentsOnClientsMergedHandler>()
            .HandleAsync(new MoveEnrollmentsOnClientsMergedCommand(tenant, survivor, retired), cancellationToken)
            .ConfigureAwait(false);

        var notifications = await sp.GetRequiredService<MoveNotificationRecordsOnClientsMergedHandler>()
            .HandleAsync(new MoveNotificationRecordsOnClientsMergedCommand(tenant, survivor, retired), cancellationToken)
            .ConfigureAwait(false);

        _logger.LogInformation(
            "Clients merged in tenant {TenantId}: {Bookings} booking(s), {WaitlistMoved} queue place(s) moved ({WaitlistRemoved} closed as a duplicate), {Parts} roster part(s), {Memberships} membership(s), {Purchases} purchase(s), {Orders} order(s), {Payments} payment(s), {Methods} card(s) on file, {ShopOrders} shop order(s) and {Enrollments} enrolment(s) moved ({Closed} of them closed as a duplicate: the survivor is already active in that plan), {Earned} gamification row(s) moved ({EarnedSkipped} left: the survivor holds the same key); notifications: {Subjects} about the client repointed, {Requests} undelivered request(s) moved ({RequestsSkipped} left), {Items} action item(s) moved and {ItemsDropped} duplicate(s) dropped, from {RetiredClientId} to {SurvivorClientId}.",
            tenant.Value, bookings.Moved, waitlist.Moved, waitlist.Removed, parts, memberships.Memberships, memberships.Purchases, payments.Orders, payments.Payments, payments.StoredMethods, shopOrders, enrollments.Moved, enrollments.Closed, gamification.Moved, gamification.Skipped, notifications.SubjectsRepointed, notifications.RequestsMoved, notifications.RequestsSkipped, notifications.ItemsMoved, notifications.ItemsDropped, retired, survivor);
    }

    private sealed record GuidValue(Guid Value);

    private sealed record ClientsMergedPayload(GuidValue? TenantId, GuidValue? SurvivorClientId, GuidValue? RetiredClientId);
}
