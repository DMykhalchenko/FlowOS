// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Payments;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;

namespace FlowOS.Web.Notifications.ActionItems;

// A row of «Потребує дії»: the item plus the name of the class it is about. The item stores a pointer, never the
// subject's state (INV of #7349), so the name is read here, at display time.
// `Pill` — what the row's tinted pill says when it is not the item type's short verb: the student's own unpaid booking says the sum («350 ₴», board ActualStudent), a #8215 projection.
// `RequestId` — the hosting request a «Підтвердити заняття» row is about (D21-K1, #7431 S6d): that row opens the studio's sheet, not a class.
// Note — the quiet second text of a row on a wide screen: the space of a «Відбій не надійшов» (board DeskActualAlarmUnended, #10559). AlarmSince — the moment that space's alarm began (#10636).
// OverpaidKopecks — how much an over-settled order holds above what it was worth (#10937 H6, only on OverSettled; the name is PayerName).
// PayerName — «Ірина Ш.» and OwedKopecks — what is still owed, only on an unpaid booking (PaymentAwaiting): the host's row names WHO has not paid, its sheet says how much (bug #9021).
public sealed record ActionItemRow(ActionItemDto Item, string? Title, Guid? SlotId, string? Pill = null, Guid? RequestId = null, string? PayerName = null, long? OwedKopecks = null, DateTimeOffset? BookedAtUtc = null, string? Note = null, DateTimeOffset? AlarmSince = null, long? OverpaidKopecks = null, long? RefundKopecks = null,
    // #11783 — the whole price of an unpaid booking's order, only when part of it is already paid: the row then says «частково, ще X» and the sheet «ще X з Y».
    long? OrderAmountKopecks = null,
    // D52-X63l — a request for a session has no date: the days it names stand where a class row has its time.
    string? WhenText = null)
{
    // A row opens a sheet when there is something to open: a class, a hosting request, or whatever `ActionItemSheets.KindOf` names. Anything else says its verb and is not a control
    // (#7311 slice 2). Asked of KindOf and not listed here: a second list of kinds left «Повернути» of an owed refund a pill that nothing happened on (#11653).
    public bool IsControl => SlotId is not null || RequestId is not null || ActionItemSheets.KindOf(this) != ActionItemSheetKind.None;
}

// «Потребує дії» (D14-H1, #7311): the open items the person can act on now. The list is the screen's single source —
// the badge of «Вхідні» counts through the same handler, so the number and the list cannot disagree (D24-Q14).
public interface IActionItemsClient
{
    Task<IReadOnlyList<ActionItemRow>> GetOpenAsync(Guid actorId, CancellationToken cancellationToken);

    /// <summary>The newest closed items, newest first — the informational rows of «Події» (D14-H8): it happened, nothing is left to do.</summary>
    Task<IReadOnlyList<ActionItemRow>> GetClosedAsync(Guid actorId, int take, CancellationToken cancellationToken);

    /// <summary>«Прибрати» on the sheet of an unpaid booking (#9210): the host clears the item without taking a payment. False when the person cannot see that item.</summary>
    Task<bool> DismissAsync(Guid actorId, Guid itemId, CancellationToken cancellationToken);
}

// Resolved per operation from a fresh scope (ADR-0014): the feed and the shell header read on the same circuit, and
// two overlapping reads on one DbContext is #2453.
//
// The spaces are read from the ACCOUNT (ISpaceAuthority.GetSpacesOfAsync, #8024), not from the claim of the role the person
// is acting in: «Потребує дії» about one studio of three is a wrong answer, and a teacher's facet carries no tenant at all.
//
// The class names are resolved by COMPOSITION here, one batched read per module and never one per row; a module's batch query
// lives in that module's Application and no module references another (owner ruling 2026-10-19, #7311 slice 2b).
public sealed class ActionItemsClient : IActionItemsClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _time;

    public ActionItemsClient(IServiceScopeFactory scopeFactory, TimeProvider time)
    {
        _scopeFactory = scopeFactory;
        _time = time;
    }

    public async Task<IReadOnlyList<ActionItemRow>> GetOpenAsync(Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var actor = new PlatformActorId(actorId);

        var refs = await PersonalNotificationsClient.ResolveRecipientRefsAsync(sp, actorId, cancellationToken).ConfigureAwait(false);
        var spaces = await sp.GetRequiredService<ISpaceAuthority>().GetSpacesOfAsync(actor, cancellationToken).ConfigureAwait(false);
        var reader = new ActionItemReader(actor, refs, spaces);

        var items = await sp.GetRequiredService<GetOpenActionsQueryHandler>()
            .HandleAsync(new GetOpenActionsQuery(reader, _time.GetUtcNow()), cancellationToken)
            .ConfigureAwait(false);
        return await ComposeRowsAsync(sp, items, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ActionItemRow>> GetClosedAsync(Guid actorId, int take, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var actor = new PlatformActorId(actorId);

        var refs = await PersonalNotificationsClient.ResolveRecipientRefsAsync(sp, actorId, cancellationToken).ConfigureAwait(false);
        var spaces = await sp.GetRequiredService<ISpaceAuthority>().GetSpacesOfAsync(actor, cancellationToken).ConfigureAwait(false);
        var reader = new ActionItemReader(actor, refs, spaces);

        var items = await sp.GetRequiredService<GetClosedActionsQueryHandler>()
            .HandleAsync(new GetClosedActionsQuery(reader, take), cancellationToken)
            .ConfigureAwait(false);
        return await ComposeRowsAsync(sp, items, cancellationToken).ConfigureAwait(false);
    }

    // The same composition for the open and the closed list: the name of the class (and the payer, the inviter) each item is about.
    private static async Task<IReadOnlyList<ActionItemRow>> ComposeRowsAsync(IServiceProvider sp, IReadOnlyList<ActionItemDto> items, CancellationToken cancellationToken)
    {
        if (items.Count == 0)
            return [];

        var overSettledOf = await ResolveOverSettledAsync(sp, items, cancellationToken).ConfigureAwait(false);
        var mergeDuplicateRefunds = await ResolveMergeDuplicateRefundsAsync(sp, items, cancellationToken).ConfigureAwait(false);
        var unconfirmedRefunds = await ResolveUnconfirmedRefundsAsync(sp, items, cancellationToken).ConfigureAwait(false);
        var slotOf = await ResolveSlotsAsync(sp, items, overSettledOf, cancellationToken).ConfigureAwait(false);
        var titles = await sp.GetRequiredService<IScheduleSlotTitleLookup>()
            .GetTitlesAsync([.. slotOf.Values.Distinct().Select(id => new ScheduleSlotId(id))], cancellationToken)
            .ConfigureAwait(false);
        var requestTitleOf = await ResolveRequestTitlesAsync(sp, items, cancellationToken).ConfigureAwait(false);
        var rentalRequesterOf = await ResolveRentalRequestersAsync(sp, items, cancellationToken).ConfigureAwait(false);
        var classlessRefundOf = await ResolveClasslessRefundsAsync(sp, items, slotOf, titles, cancellationToken).ConfigureAwait(false);
        var unpaid = items.Where(i => i is { Type: ActionItemType.PaymentAwaiting, SubjectKind: ActionItemSubjectKind.Booking }).ToList();
        // The time at the start of an unpaid booking's row, and of an over-settled order's, is the time of the CLASS (boards ActualHostUnpaid, ActualHostOverpaid).
        var timed = items.Where(i => i.Type is ActionItemType.PaymentAwaiting or ActionItemType.OverSettled or ActionItemType.MergeDoublePaid).ToList();
        var starts = timed.Count == 0
            ? new Dictionary<ScheduleSlotId, DateTimeOffset>()
            : (await sp.GetRequiredService<IScheduleSlotStartLookup>()
                .GetStartsAsync([.. timed.Where(i => slotOf.ContainsKey(i.Id)).Select(i => new ScheduleSlotId(slotOf[i.Id])).Distinct()], cancellationToken)
                .ConfigureAwait(false)).ToDictionary(p => p.Key, p => p.Value);
        var payerOf = await ResolvePayersAsync(sp, unpaid, cancellationToken).ConfigureAwait(false);
        foreach (var (itemId, walkIn) in await ResolveWalkInsAsync(sp, items, cancellationToken).ConfigureAwait(false))
            payerOf[itemId] = walkIn;
        var inviterOf = await ResolveInvitersAsync(sp, items, cancellationToken).ConfigureAwait(false);
        var spaceAccessOf = await ResolveSpaceInvitationTitlesAsync(sp, items, cancellationToken).ConfigureAwait(false);
        var contactAskOf = await ResolveContactAskTitlesAsync(sp, items, cancellationToken).ConfigureAwait(false);
        var sessionRequestOf = await ResolveSessionRequestsAsync(sp, items, cancellationToken).ConfigureAwait(false);
        var teacherSeekOf = await ResolveTeacherSeekRequestsAsync(sp, items, cancellationToken).ConfigureAwait(false);
        var hallOfferOf = await ResolveHallSeekOffersAsync(sp, items, cancellationToken).ConfigureAwait(false);
        var hallMatchOf = await ResolveHallSeekMatchesAsync(sp, items, cancellationToken).ConfigureAwait(false);
        var leaderNeededOf = await ResolveLeaderNeededTitlesAsync(sp, items, slotOf, cancellationToken).ConfigureAwait(false);
        var spaceNameOf = await ResolveAlarmSpaceNamesAsync(sp, items, cancellationToken).ConfigureAwait(false);
        var alarmSinceOf = await ResolveAlarmSinceAsync(sp, items, cancellationToken).ConfigureAwait(false);
        var lowAttendanceOf = await ResolveLowAttendanceCountsAsync(sp, items, cancellationToken).ConfigureAwait(false);

        // «Марія Б.» is what the row of an invitation names (board ActualStudentInvite) — who invites, not the class (the sheet names the class).
        return [.. items.Select(item =>
        {
            var row = RowOf(item, slotOf, titles, requestTitleOf, starts, payerOf);
            // #7486 layer 8d — the one refund item that follows «Повернути одну» says where the money came from.
            if (mergeDuplicateRefunds.Contains(item.Id))
                return row with { Note = sp.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.SharedResource>>()["Actual.Actions.MergeDuplicate"].Value };

            // #10937 layer 7 (board ActualHostRefundUnconfirmed) — a refund the provider could not confirm: the same row, now «Ім'я · повернення не підтверджено» with the pill «Перевірити»; its sheet is the host's choice.
            if (unconfirmedRefunds.TryGetValue(item.Id, out var unconfirmedPayer))
            {
                var shared = sp.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.SharedResource>>();
                var unconfirmed = shared["Actual.Actions.RefundUnconfirmed"].Value;
                return row with
                {
                    Pill = shared["Actual.Actions.Verb.Check"].Value,
                    Note = string.IsNullOrWhiteSpace(unconfirmedPayer) ? unconfirmed : $"{unconfirmedPayer} · {unconfirmed}",
                };
            }

            // #11758 (board ActualTeacherMoney) — money of a payment that is not a class (a membership, a gift, a shop order) has no class to name the row: who is owed, and how much.
            if (classlessRefundOf.TryGetValue(item.Id, out var refund))
                return row with { Title = refund.Who, RefundKopecks = refund.Kopecks };

            if (item.Type is ActionItemType.OverSettled or ActionItemType.MergeDoublePaid)
            {
                // Board ActualHostOverpaid: «Вечірня віньяса» and «Оксана Т. · переплата 300 ₴». An order that is not a class (a membership, a shop order) names what it was for.
                var over = overSettledOf.GetValueOrDefault(item.Id);
                return row with
                {
                    Title = row.Title ?? (over is null ? null : PaymentDescriptionFormatter.Localize(over.Description)),
                    PayerName = over?.Name,
                    OverpaidKopecks = over?.OverpaidKopecks,
                };
            }

            if (item.Type == ActionItemType.AlarmUnended)
                return row with
                {
                    Title = sp.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.SharedResource>>()["Actual.Actions.AlarmUnended"].Value,
                    Note = spaceNameOf.GetValueOrDefault(item.Id),
                    AlarmSince = alarmSinceOf.TryGetValue(item.Id, out var alarmSince) ? alarmSince : null,
                };

            if (spaceAccessOf.TryGetValue(item.Id, out var spaceTitle))
                return row with { Title = spaceTitle };

            if (contactAskOf.TryGetValue(item.Id, out var contactTitle))
                return row with { Title = contactTitle };

            if (sessionRequestOf.TryGetValue(item.Id, out var sessionRequest))
                return row with { Title = sessionRequest.Title, WhenText = sessionRequest.Days, Note = sessionRequest.Addressee };

            // D52-X63c (board SpaceSeekTeacherSheet) — «Звукотерапія» over «Простір Дихання шукає»: the discipline asked for and who asks.
            if (teacherSeekOf.TryGetValue(item.Id, out var teacherSeek))
                return row with { Title = teacherSeek.Discipline, Note = teacherSeek.Asks };

            // D52-X63b (board HallOfferSheet) — «вт, чт 19:00  Світлий зал · пропозиція»: «Світлий зал · пропозиція» and when; the host's name and the price are the sheet's.
            if (hallOfferOf.TryGetValue(item.Id, out var hallOffer))
                return row with { Title = hallOffer.Title, WhenText = hallOffer.When };

            // D52-X63x (4) (board ActualHallSeekMatch) — «вт, чт 19:00  Камерний зал»: the hall that fits the request and when the request asks; the rest is the sheet's.
            if (hallMatchOf.TryGetValue(item.Id, out var hallMatch))
                return row with { Title = hallMatch.Title, WhenText = hallMatch.When };

            // D52-V4 (board ActualContact): «Ваші контакти закриті» — the offer names nobody, it is about the person's own contact.
            if (item.Type == ActionItemType.ContactOffer)
                return row with { Title = sp.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.SharedResource>>()["Actual.Actions.ContactOffer"].Value };

            if (leaderNeededOf.TryGetValue(item.Id, out var leaderTitle))
                return row with { Title = leaderTitle };

            // Board ActualRent (#11654): the row is ONE line, the time and «Ірина К. · оренда» — who asks, not the hall (the sheet it opens names the hall). A teacher whose name
            // cannot be read is «{unknown} · оренда», the same word the sheet and the halls list already use.
            if (item.SubjectKind == ActionItemSubjectKind.HallRentalRequest)
            {
                var shared = sp.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.SharedResource>>();
                var who = rentalRequesterOf.GetValueOrDefault(item.Id) ?? shared["Halls.RequesterUnknown"].Value;
                return row with { Title = $"{who} · {shared["Actual.Actions.Rental"].Value}" };
            }

            // DEC-255 D21-S5 (#7432, board SubstStudent) — «Вечірня віньяса · заміна»: the booked person's row names the class and says it changed leader.
            // D50-S4 (#7677, board ScnWarn) — «Вечірня віньяса · записано 2 з 12 · провести / перенести / скасувати»: the count is read now, not when the row was opened.
            if (lowAttendanceOf.TryGetValue(item.Id, out var lowAttendance) && row.Title is { Length: > 0 } lowTitle)
            {
                var shared = sp.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.SharedResource>>();
                return row with
                {
                    Title = lowAttendance is { } counts
                        ? string.Format(shared["Actual.Actions.LowAttendance"].Value, lowTitle, counts.Booked, counts.Capacity)
                        : string.Format(shared["Actual.Actions.LowAttendanceNoCount"].Value, lowTitle),
                };
            }

            if (item.Type == ActionItemType.LeaderChanged && row.Title is { Length: > 0 } classTitle)
                return row with { Title = string.Format(sp.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.SharedResource>>()["Actual.Actions.LeaderChanged"].Value, classTitle) };

            return inviterOf.TryGetValue(item.Id, out var inviter) ? row with { Title = inviter } : row;
        })];
    }

    public async Task<bool> DismissAsync(Guid actorId, Guid itemId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var actor = new PlatformActorId(actorId);

        var refs = await PersonalNotificationsClient.ResolveRecipientRefsAsync(sp, actorId, cancellationToken).ConfigureAwait(false);
        var spaces = await sp.GetRequiredService<ISpaceAuthority>().GetSpacesOfAsync(actor, cancellationToken).ConfigureAwait(false);

        return await sp.GetRequiredService<DismissActionItemHandler>()
            .HandleAsync(new DismissActionItemCommand(new ActionItemReader(actor, refs, spaces), itemId, _time.GetUtcNow()), cancellationToken)
            .ConfigureAwait(false);
    }

    // The class (slot id) each item is about, for the subjects that lead to one — ONE batched read per module:
    //   Slot        — the class itself;
    //   Occurrence  — Attendance says which class it belongs to;
    //   Booking     — Booking says which class it is for («Оплата очікується»);
    //   Order       — an over-settled order: its subject ref is a booking's, as a payment's order is (#10937 H6);
    //   Payment     — Payments says what the order was paid for (a booking's subject ref, or something that is not a class — a membership,
    //                 a shop order — which leads nowhere), then the booking leads to its class («Повернути»).
    // A subject that leads to no class leaves the item out of the result; its row shows the verb alone and is not a control.
    private static async Task<Dictionary<Guid, Guid>> ResolveSlotsAsync(
        IServiceProvider sp, IReadOnlyList<ActionItemDto> items, Dictionary<Guid, OverSettled> overSettledOf, CancellationToken cancellationToken)
    {
        var slotOf = new Dictionary<Guid, Guid>();
        foreach (var item in items.Where(i => i.SubjectKind == ActionItemSubjectKind.Slot))
            slotOf[item.Id] = item.SubjectId;

        var occurrences = items.Where(i => i.SubjectKind == ActionItemSubjectKind.Occurrence).ToList();
        if (occurrences.Count > 0)
        {
            var slots = await sp.GetRequiredService<IActOccurrenceSlotLookup>()
                .GetSlotIdsAsync([.. occurrences.Select(i => new ActOccurrenceId(i.SubjectId)).Distinct()], cancellationToken)
                .ConfigureAwait(false);
            foreach (var item in occurrences)
                if (slots.TryGetValue(new ActOccurrenceId(item.SubjectId), out var slotId))
                    slotOf[item.Id] = slotId;
        }

        // The booking behind each item that has one — directly, or through the payment's order.
        var bookingOf = items.Where(i => i.SubjectKind == ActionItemSubjectKind.Booking).ToDictionary(i => i.Id, i => i.SubjectId);

        var payments = items.Where(i => i.SubjectKind == ActionItemSubjectKind.Payment).ToList();
        if (payments.Count > 0)
        {
            var subjects = await sp.GetRequiredService<IPaymentOrderSubjectLookup>()
                .GetCurrentSubjectRefsAsync([.. payments.Select(i => new PaymentId(i.SubjectId)).Distinct()], cancellationToken)
                .ConfigureAwait(false);
            foreach (var item in payments)
                if (subjects.TryGetValue(new PaymentId(item.SubjectId), out var subjectRef)
                    && BookingPaymentOrderId.TryParseBookingId(subjectRef, out var bookingId))
                    bookingOf[item.Id] = bookingId;
        }

        // An over-settled order leads to the class its subject ref names, when it is a booking's.
        foreach (var (itemId, over) in overSettledOf)
            if (BookingPaymentOrderId.TryParseBookingId(over.SubjectRef, out var overBookingId))
                bookingOf[itemId] = overBookingId;

        if (bookingOf.Count > 0)
        {
            var slots = await sp.GetRequiredService<IBookingSlotLookup>()
                .GetSlotIdsAsync([.. bookingOf.Values.Distinct().Select(id => new BookingId(id))], cancellationToken)
                .ConfigureAwait(false);
            foreach (var (itemId, bookingId) in bookingOf)
                if (slots.TryGetValue(new BookingId(bookingId), out var slotId))
                    slotOf[itemId] = slotId;
        }

        return slotOf;
    }

    // #11654 — the short name of the teacher who asks for the hall; one lookup of the requests, one profile read per distinct teacher. A name that cannot be read leaves the row without one.
    private static async Task<Dictionary<Guid, string>> ResolveRentalRequestersAsync(
        IServiceProvider sp, IReadOnlyList<ActionItemDto> items, CancellationToken cancellationToken)
    {
        var requests = items.Where(i => i.SubjectKind == ActionItemSubjectKind.HallRentalRequest).ToList();
        var result = new Dictionary<Guid, string>();
        if (requests.Count == 0)
            return result;

        var requesterOf = await sp.GetRequiredService<IHallRentalRequestHallLookup>()
            .GetRequesterIdsAsync([.. requests.Select(i => new HallRentalRequestId(i.SubjectId)).Distinct()], cancellationToken)
            .ConfigureAwait(false);
        var practitioners = sp.GetRequiredService<FlowOS.Web.Practitioner.IPractitionerClient>();
        var names = new Dictionary<Guid, string?>();
        foreach (var item in requests)
        {
            if (!requesterOf.TryGetValue(new HallRentalRequestId(item.SubjectId), out var requester))
                continue;

            if (!names.TryGetValue(requester.Value, out var name))
            {
                var profile = await practitioners.GetOwnProfileAsync(requester, cancellationToken).ConfigureAwait(false);
                var parts = (profile?.DisplayName ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                names[requester.Value] = name = parts.Length == 0 ? null : ShortName(parts[0], parts.Length > 1 ? parts[^1] : null);
            }

            if (name is not null)
                result[item.Id] = name;
        }

        return result;
    }

    // A hosting request names the CLASS the teacher asked for; the row is a control — it opens the studio's sheet «Підтвердити / Відхилити» (board HostingRequest).
    private static async Task<Dictionary<Guid, string>> ResolveRequestTitlesAsync(
        IServiceProvider sp, IReadOnlyList<ActionItemDto> items, CancellationToken cancellationToken)
    {
        var requests = items.Where(i => i.SubjectKind == ActionItemSubjectKind.SlotHostingRequest).ToList();
        var result = new Dictionary<Guid, string>();
        if (requests.Count > 0)
        {
            var titles = await sp.GetRequiredService<ISlotHostingRequestTitleLookup>()
                .GetTitlesAsync([.. requests.Select(i => new SlotHostingRequestId(i.SubjectId)).Distinct()], cancellationToken)
                .ConfigureAwait(false);

            foreach (var item in requests)
                if (titles.TryGetValue(new SlotHostingRequestId(item.SubjectId), out var title))
                    result[item.Id] = title;
        }

        foreach (var (itemId, title) in await ResolveSubstitutionTitlesAsync(sp, items, cancellationToken).ConfigureAwait(false))
            result[itemId] = title;

        return result;
    }

    // DEC-255 D21-S1/S4 (#7432, board ActualSubst) — «Марія не зможе»: the host's row of a class that needs a replacement names the leader who is leaving it, by first name. A class
    // whose leader cannot be read keeps the class title.
    private static async Task<Dictionary<Guid, string>> ResolveLeaderNeededTitlesAsync(
        IServiceProvider sp, IReadOnlyList<ActionItemDto> items, Dictionary<Guid, Guid> slotOf, CancellationToken cancellationToken)
    {
        var needed = items.Where(i => i is { Type: ActionItemType.LeaderNeeded, TenantId: not null } && slotOf.ContainsKey(i.Id)).ToList();
        var result = new Dictionary<Guid, string>();
        if (needed.Count == 0)
            return result;

        var slots = sp.GetRequiredService<IScheduleSlotRepository>();
        var instructors = sp.GetRequiredService<IStudioInstructorRepository>();
        var localizer = sp.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.SharedResource>>();
        foreach (var item in needed)
        {
            var tenant = new TenantId(item.TenantId!.Value);
            var slot = await slots.FindAsync(new ScheduleSlotId(slotOf[item.Id]), tenant, cancellationToken).ConfigureAwait(false);
            if (slot?.InstructorId is not { } leaderId)
                continue;

            var leader = await instructors.FindAsync(leaderId, tenant, cancellationToken).ConfigureAwait(false);
            var first = leader?.DisplayName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
            if (!string.IsNullOrEmpty(first))
                result[item.Id] = string.Format(localizer["Actual.Actions.LeaderCannot"].Value, first);
        }

        return result;
    }

    // DEC-255 D21-S3 (#7432, board SubstReq) — «Марія просить замінити»: the row of a request to take a class over names WHO asks, in the teacher's own «Потребує дії»; the sheet names the class.
    // A requester whose name cannot be read leaves the row with its verb alone.
    private static async Task<Dictionary<Guid, string>> ResolveSubstitutionTitlesAsync(IServiceProvider sp, IReadOnlyList<ActionItemDto> items, CancellationToken cancellationToken)
    {
        var asked = items.Where(i => i is { Type: ActionItemType.SubstitutionRequest, SubjectKind: ActionItemSubjectKind.SubstitutionRequest, TenantId: not null }).ToList();
        var result = new Dictionary<Guid, string>();
        if (asked.Count == 0)
            return result;

        var requests = sp.GetRequiredService<ISubstitutionRequestRepository>();
        var practitioners = sp.GetRequiredService<FlowOS.Web.Practitioner.IPractitionerClient>();
        var localizer = sp.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.SharedResource>>();
        var names = new Dictionary<Guid, string?>();
        foreach (var item in asked)
        {
            var request = await requests.FindAsync(new TenantId(item.TenantId!.Value), new SubstitutionRequestId(item.SubjectId), cancellationToken).ConfigureAwait(false);
            if (request is null)
                continue;

            var requester = request.RequestedByActorId.Value;
            if (!names.TryGetValue(requester, out var name))
            {
                var profile = await practitioners.GetOwnProfileAsync(request.RequestedByActorId, cancellationToken).ConfigureAwait(false);
                var parts = (profile?.DisplayName ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                names[requester] = name = parts.Length == 0 ? null : ShortName(parts[0], parts.Length > 1 ? parts[^1] : null);
            }

            if (name is not null)
                result[item.Id] = string.Format(localizer["Actual.Actions.SubstitutionAsked"].Value, name);
        }

        return result;
    }

    private sealed record Payer(string? Name, long? OwedKopecks, DateTimeOffset? BookedAtUtc = null, long? OrderAmountKopecks = null);

    // The payer of each unpaid booking, as the studio's own client card names them, and what is still owed on its order: the order of the booking says who owes (a CRM client; a
    // payer that is only an account has no card here and is left unnamed, never guessed). Sequential — the scope shares one DbContext.
    // «Walk-in без відмітки» (#7921) — who the walk-in is and when the booking was made: the booking says the client and the time, the studio's card says the name. A client that cannot
    // be read keeps no name; the row still stands (the sheet says «Без імені»).
    private static async Task<Dictionary<Guid, Payer>> ResolveWalkInsAsync(
        IServiceProvider sp, IReadOnlyList<ActionItemDto> items, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, Payer>();
        var walkIns = items.Where(i => i is { Type: ActionItemType.WalkInUnmarked, SubjectKind: ActionItemSubjectKind.Booking, TenantId: not null }).ToList();
        if (walkIns.Count == 0)
            return result;

        var bookings = (await sp.GetRequiredService<IBookingRepository>()
            .GetByIdsAsync([.. walkIns.Select(i => new BookingId(i.SubjectId)).Distinct()], cancellationToken).ConfigureAwait(false))
            .ToDictionary(b => b.Id.Value);
        var clients = sp.GetRequiredService<GetClientQueryHandler>();
        foreach (var item in walkIns)
        {
            if (!bookings.TryGetValue(item.SubjectId, out var booking))
                continue;

            string? name = null;
            if (booking.Subject.Kind == BookingSubjectKind.Client)
            {
                var client = await clients.HandleAsync(
                    new GetClientQuery(new TenantId(item.TenantId!.Value), new FlowOS.Modules.CRM.Domain.ValueObjects.ClientId(booking.Subject.Id)), cancellationToken).ConfigureAwait(false);
                if (client is { IsErased: false })
                    name = ShortName(client.FirstName, client.LastName);
            }

            result[item.Id] = new Payer(name, null, booking.ConfirmedAtUtc);
        }

        return result;
    }

    private static async Task<Dictionary<Guid, Payer>> ResolvePayersAsync(
        IServiceProvider sp, IReadOnlyList<ActionItemDto> unpaid, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, Payer>();
        if (unpaid.Count == 0)
            return result;

        var orders = sp.GetRequiredService<IOrderRepository>();
        var payments = sp.GetRequiredService<IPaymentRepository>();
        var clients = sp.GetRequiredService<GetClientQueryHandler>();
        var clientRepository = sp.GetRequiredService<IClientRepository>();
        foreach (var item in unpaid.Where(i => i.TenantId is not null))
        {
            var tenant = new TenantId(item.TenantId!.Value);
            var order = await orders.FindBySubjectRefAsync(tenant, BookingPaymentOrderId.For(item.SubjectId), cancellationToken).ConfigureAwait(false);
            if (order is null)
                continue;

            var settlements = await payments.GetByOrderAsync(order.Id, tenant, cancellationToken).ConfigureAwait(false);
            var owed = order.OutstandingKopecks(settlements.Select(SettlementLine.From));

            var name = await PayerNameOfAsync(clients, clientRepository, tenant, order, item.ForSpace ? null : sp.GetRequiredService<FlowOS.Web.Student.IStudentClient>(), cancellationToken).ConfigureAwait(false);

            result[item.Id] = new Payer(name, owed > 0 ? owed : null, OrderAmountKopecks: owed > 0 && owed < order.AmountDueKopecks ? order.AmountDueKopecks : null);
        }

        return result;
    }

    // A booking made by the student themselves is paid by their ACCOUNT; the studio's card of that person is the client linked to it in this space. A practitioner's own row (#11704) may have no such card —
    // a person who booked by the actor route is no studio's client — so it names them from their profile (`profiles`, given only for such a row).
    private static async Task<string?> PayerNameOfAsync(
        GetClientQueryHandler clients, IClientRepository clientRepository, TenantId tenant, Order order, FlowOS.Web.Student.IStudentClient? profiles, CancellationToken cancellationToken)
    {
        if (order.ClientId.AsCrmClientId is { } crmId)
        {
            var client = await clients.HandleAsync(new GetClientQuery(tenant, new FlowOS.Modules.CRM.Domain.ValueObjects.ClientId(crmId)), cancellationToken).ConfigureAwait(false);
            return client is { IsErased: false } ? ShortName(client.FirstName, client.LastName) : null;
        }

        if (order.ClientId.AsPlatformActorId is { } payerActor)
        {
            var linked = await clientRepository.GetByLinkedActorAcrossTenantsAsync(payerActor, cancellationToken).ConfigureAwait(false);
            if (linked.FirstOrDefault(c => c.TenantId == tenant && !c.IsErased) is { } card)
                return ShortName(card.FirstName, card.LastName);

            if (profiles is not null)
            {
                var profile = await profiles.GetOwnProfileAsync(payerActor, cancellationToken).ConfigureAwait(false);
                var parts = (profile?.DisplayName ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                return parts.Length == 0 ? null : ShortName(parts[0], parts.Length > 1 ? parts[^1] : null);
            }
        }

        return null;
    }

    // #10937 H6 (board ActualHostOverpaid) — what each over-settled order's row says: who overpaid, by how much, what the order was for. An item whose order has no excess any more
    // (the refund was recorded and the item has not closed yet) is left out, so the row never names an amount that is not owed (it keeps its verb and the class, and no caption).
    private sealed record OverSettled(string SubjectRef, string? Name, long OverpaidKopecks, string Description);

    private static async Task<Dictionary<Guid, OverSettled>> ResolveOverSettledAsync(
        IServiceProvider sp, IReadOnlyList<ActionItemDto> items, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, OverSettled>();
        var overSettled = items.Where(i => i is { Type: ActionItemType.OverSettled or ActionItemType.MergeDoublePaid, SubjectKind: ActionItemSubjectKind.Order, TenantId: not null }).ToList();
        if (overSettled.Count == 0)
            return result;

        var orders = sp.GetRequiredService<IOrderRepository>();
        var payments = sp.GetRequiredService<IPaymentRepository>();
        var clients = sp.GetRequiredService<GetClientQueryHandler>();
        var clientRepository = sp.GetRequiredService<IClientRepository>();
        foreach (var item in overSettled)
        {
            var tenant = new TenantId(item.TenantId!.Value);
            var order = await orders.FindAsync(new OrderId(item.SubjectId), tenant, cancellationToken).ConfigureAwait(false);
            if (order is null)
                continue;

            var settlements = await payments.GetByOrderAsync(order.Id, tenant, cancellationToken).ConfigureAwait(false);
            var outstanding = order.OutstandingKopecks(settlements.Select(SettlementLine.From));
            if (outstanding >= 0)
                continue;

            var name = await PayerNameOfAsync(clients, clientRepository, tenant, order, item.ForSpace ? null : sp.GetRequiredService<FlowOS.Web.Student.IStudentClient>(), cancellationToken).ConfigureAwait(false);
            result[item.Id] = new OverSettled(order.CurrentSubjectRef, name, -outstanding, order.Description);
        }

        return result;
    }

    // #7486 layer 8d — the refund items whose payment was marked owed back by «Повернути одну» (RefundOwedReason.MergeDuplicate). Refund items are few, so one read each.
    private static async Task<HashSet<Guid>> ResolveMergeDuplicateRefundsAsync(IServiceProvider sp, IReadOnlyList<ActionItemDto> items, CancellationToken cancellationToken)
    {
        var refunds = items.Where(i => i is { Type: ActionItemType.RefundOwed, SubjectKind: ActionItemSubjectKind.Payment, TenantId: not null }).ToList();
        var result = new HashSet<Guid>();
        if (refunds.Count == 0)
            return result;

        var payments = sp.GetRequiredService<IPaymentRepository>();
        foreach (var item in refunds)
        {
            var payment = await payments.FindAsync(new PaymentId(item.SubjectId), new TenantId(item.TenantId!.Value), cancellationToken).ConfigureAwait(false);
            if (payment?.RefundReason == RefundOwedReason.MergeDuplicate)
                result.Add(item.Id);
        }

        return result;
    }

    // #10937 layer 7 — the refund items whose payment has a refund attempt the provider could not confirm (and the name of its client). Refund items are few, so one read each.
    private static async Task<Dictionary<Guid, string?>> ResolveUnconfirmedRefundsAsync(IServiceProvider sp, IReadOnlyList<ActionItemDto> items, CancellationToken cancellationToken)
    {
        var refunds = items.Where(i => i is { Type: ActionItemType.RefundOwed, SubjectKind: ActionItemSubjectKind.Payment, TenantId: not null }).ToList();
        var result = new Dictionary<Guid, string?>();
        if (refunds.Count == 0)
            return result;

        var payments = sp.GetRequiredService<IPaymentRepository>();
        foreach (var item in refunds)
        {
            var tenant = new TenantId(item.TenantId!.Value);
            var original = new PaymentId(item.SubjectId);
            if (await payments.FindUnconfirmedRefundOfAsync(tenant, original, cancellationToken).ConfigureAwait(false) is null)
                continue;

            result[item.Id] = (await payments.FindAsync(original, tenant, cancellationToken).ConfigureAwait(false))?.ClientDisplayName;
        }

        return result;
    }

    private sealed record ClasslessRefund(string Who, long Kopecks);

    // #11758 — the refund items no class names, read from their payment: the payer when the studio knows one, otherwise what the money was for, and the figure the payments cell shows. Refund items are few, so one read each.
    private static async Task<Dictionary<Guid, ClasslessRefund>> ResolveClasslessRefundsAsync(IServiceProvider sp, IReadOnlyList<ActionItemDto> items, Dictionary<Guid, Guid> slotOf,
        IReadOnlyDictionary<ScheduleSlotId, string> titles, CancellationToken cancellationToken)
    {
        var refunds = items.Where(i => i is { Type: ActionItemType.RefundOwed, SubjectKind: ActionItemSubjectKind.Payment, TenantId: not null } && !(slotOf.TryGetValue(i.Id, out var slot) && titles.ContainsKey(new ScheduleSlotId(slot)))).ToList();
        var result = new Dictionary<Guid, ClasslessRefund>();
        if (refunds.Count == 0)
            return result;

        var payments = sp.GetRequiredService<IPaymentRepository>();
        foreach (var item in refunds)
        {
            var payment = await payments.FindAsync(new PaymentId(item.SubjectId), new TenantId(item.TenantId!.Value), cancellationToken).ConfigureAwait(false);
            if (payment is null)
                continue;

            var dto = await PaymentDto.FromAsync(payment, payments, cancellationToken).ConfigureAwait(false);
            var who = dto.ClientDisplayName is { Length: > 0 } payer ? payer : PaymentDescriptionFormatter.Localize(dto.Description);
            result[item.Id] = new ClasslessRefund(who, dto.FigureKopecks);
        }

        return result;
    }

    // DEC-394 — the teacher behind each invitation: the booking says who invited, the practitioner profile says the name; one batched pass, an item whose teacher cannot be read keeps the class title.
    private static async Task<Dictionary<Guid, string>> ResolveInvitersAsync(IServiceProvider sp, IReadOnlyList<ActionItemDto> items, CancellationToken cancellationToken)
    {
        var invitations = items.Where(i => i is { Type: ActionItemType.ClassInvitation, SubjectKind: ActionItemSubjectKind.Booking }).ToList();
        var result = new Dictionary<Guid, string>();
        if (invitations.Count == 0)
            return result;

        var bookings = sp.GetRequiredService<IBookingRepository>();
        var practitioners = sp.GetRequiredService<FlowOS.Web.Practitioner.IPractitionerClient>();
        var names = new Dictionary<Guid, string?>();
        foreach (var item in invitations)
        {
            var booking = await bookings.FindInvitationAsync(new BookingId(item.SubjectId), cancellationToken).ConfigureAwait(false);
            if (booking?.InvitedByActorId is not { } teacher)
                continue;

            if (!names.TryGetValue(teacher, out var name))
            {
                var profile = await practitioners.GetOwnProfileAsync(new PlatformActorId(teacher), cancellationToken).ConfigureAwait(false);
                // «Марія Бондар» → «Марія Б.»: the first name and the first letter of the last word.
                var parts = (profile?.DisplayName ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                names[teacher] = name = parts.Length == 0 ? null : ShortName(parts[0], parts.Length > 1 ? parts[^1] : null);
            }

            if (name is not null)
                result[item.Id] = name;
        }

        return result;
    }

    // D52-X63l (board ActualSeekRequest) — «вт, чт  Ірина Мороз · запит»: who asks and the days asked for, read from the request. A person with no student profile reads as the generic «Учень».
    // D52-X94 (#12891) — the second line says where it was addressed: «вам» (to the person) or «до <простір>» (to a space), so a host who also teaches tells the two apart.
    private static async Task<Dictionary<Guid, (string Title, string? Days, string? Addressee)>> ResolveSessionRequestsAsync(IServiceProvider sp, IReadOnlyList<ActionItemDto> items, CancellationToken cancellationToken)
    {
        var asks = items.Where(i => i is { Type: ActionItemType.SessionRequest, SubjectKind: ActionItemSubjectKind.SessionInterestRequest }).ToList();
        var result = new Dictionary<Guid, (string, string?, string?)>();
        if (asks.Count == 0)
            return result;

        var requests = sp.GetRequiredService<FlowOS.Modules.Relationships.Application.Queries.ISessionInterestRequestRepository>();
        var tenants = sp.GetRequiredService<FlowOS.Modules.Platform.Application.Tenants.ITenantRepository>();
        var students = sp.GetRequiredService<FlowOS.Modules.Relationships.Application.Queries.IStudentProfileRepository>();
        var localizer = sp.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.SharedResource>>();
        foreach (var item in asks)
        {
            var request = await requests.FindAsync(new FlowOS.Modules.Relationships.Domain.ValueObjects.SessionInterestRequestId(item.SubjectId), cancellationToken).ConfigureAwait(false);
            var name = request is null ? null : (await students.FindByActorAsync(request.StudentId, cancellationToken).ConfigureAwait(false))?.DisplayName;
            var days = request is null ? null : FlowOS.Web.Relationships.SessionInterestFormatter.Days(request.When);
            var space = item is { ForSpace: true, TenantId: { } studio } ? await tenants.FindAsync(new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(studio), cancellationToken).ConfigureAwait(false) : null;
            var addressee = item.ForSpace ? space is null ? null : string.Format(localizer["Actual.Actions.SessionRequestToSpace"].Value, space.Name) : localizer["Actual.Actions.SessionRequestToYou"].Value;
            result[item.Id] = (string.Format(localizer["Actual.Actions.SessionRequest"].Value, string.IsNullOrWhiteSpace(name) ? FlowOS.Web.Relationships.SessionInterestFormatter.StudentFallback() : name), days, addressee);
        }

        return result;
    }

    // D52-X63c (#12156, board SpaceSeekTeacherSheet) — the discipline a space looks for and the space's name, read from the request. A request or a space that cannot be read leaves the bare row.
    private static async Task<Dictionary<Guid, (string Discipline, string? Asks)>> ResolveTeacherSeekRequestsAsync(IServiceProvider sp, IReadOnlyList<ActionItemDto> items, CancellationToken cancellationToken)
    {
        var asks = items.Where(i => i is { Type: ActionItemType.TeacherSeekRequest, SubjectKind: ActionItemSubjectKind.TeacherSeekRequest }).ToList();
        var result = new Dictionary<Guid, (string, string?)>();
        if (asks.Count == 0)
            return result;

        var requests = sp.GetRequiredService<FlowOS.Modules.Relationships.Application.Queries.ITeacherSeekRepository>();
        var tenants = sp.GetRequiredService<FlowOS.Modules.Platform.Application.Tenants.ITenantRepository>();
        var localizer = sp.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.SharedResource>>();
        var taxonomy = sp.GetRequiredService<FlowOS.BuildingBlocks.Domain.Taxonomy.IDisciplineTaxonomyReader>().GetAll();
        foreach (var item in asks)
        {
            var request = await requests.FindRequestForAnswerAsync(new FlowOS.Modules.Relationships.Domain.ValueObjects.TeacherSeekRequestId(item.SubjectId), cancellationToken).ConfigureAwait(false);
            if (request is null)
                continue;

            var space = await tenants.FindAsync(request.TenantId, cancellationToken).ConfigureAwait(false);
            result[item.Id] = (FlowOS.Web.Localization.DisciplineDisplayName.Resolve(request.Discipline, taxonomy), space is null ? null : string.Format(localizer["Actual.Actions.TeacherSeek"].Value, space.Name));
        }

        return result;
    }

    // D52-X63b (#12320, board HallOfferSheet) — the hall a host offered, and the days and time offered (the host's own clock, as the offer stores them). An offer or a hall that cannot be read leaves the bare row.
    private static async Task<Dictionary<Guid, (string Title, string When)>> ResolveHallSeekOffersAsync(IServiceProvider sp, IReadOnlyList<ActionItemDto> items, CancellationToken cancellationToken)
    {
        var offered = items.Where(i => i is { Type: ActionItemType.HallSeekOffer, SubjectKind: ActionItemSubjectKind.HallSeekOffer }).ToList();
        var result = new Dictionary<Guid, (string, string)>();
        if (offered.Count == 0)
            return result;

        var offers = await sp.GetRequiredService<FlowOS.Modules.Leasing.Application.Queries.IHallSeekOfferRepository>()
            .ListByIdsAsync([.. offered.Select(i => FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekOfferId.From(i.SubjectId))], cancellationToken).ConfigureAwait(false);
        var names = await sp.GetRequiredService<FlowOS.Modules.Scheduling.Application.Queries.IHallNameLookup>()
            .GetNamesAsync([.. offers.Select(o => o.HallId).Distinct()], cancellationToken).ConfigureAwait(false);
        var admin = sp.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.AdminResource>>();
        var shared = sp.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.SharedResource>>();
        var weekDays = new[]
        {
            FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekDays.Monday, FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekDays.Tuesday, FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekDays.Wednesday,
            FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekDays.Thursday, FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekDays.Friday, FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekDays.Saturday,
            FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekDays.Sunday,
        };
        foreach (var item in offered)
        {
            var offer = offers.FirstOrDefault(o => o.Id.Value == item.SubjectId);
            if (offer is null)
                continue;

            var days = string.Join(", ", weekDays.Where(d => offer.Days.HasFlag(d)).Select(d => admin[$"HallSeek.Day.{d}"].Value));
            result[item.Id] = (string.Format(shared["Actual.Actions.HallSeekOffer"].Value, names.GetValueOrDefault(offer.HallId) ?? string.Empty).TrimStart(' ', '·'), $"{days} {offer.StartTime.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)}");
        }

        return result;
    }

    // D52-X63x (4) (#12375, board ActualHallSeekMatch) — the hall a notice names, and the days and time or part of the day the request asks. A notice, a request or a hall that cannot be read leaves the bare row.
    private static async Task<Dictionary<Guid, (string Title, string When)>> ResolveHallSeekMatchesAsync(IServiceProvider sp, IReadOnlyList<ActionItemDto> items, CancellationToken cancellationToken)
    {
        var matched = items.Where(i => i is { Type: ActionItemType.HallSeekMatch, SubjectKind: ActionItemSubjectKind.HallSeekNotice }).ToList();
        var result = new Dictionary<Guid, (string, string)>();
        if (matched.Count == 0)
            return result;

        var notices = await sp.GetRequiredService<FlowOS.Modules.Leasing.Application.Queries.IHallSeekNoticeRepository>()
            .ListByIdsAsync([.. matched.Select(i => FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekNoticeId.From(i.SubjectId))], cancellationToken).ConfigureAwait(false);
        var names = await sp.GetRequiredService<FlowOS.Modules.Scheduling.Application.Queries.IHallNameLookup>()
            .GetNamesAsync([.. notices.Select(n => n.HallId).Distinct()], cancellationToken).ConfigureAwait(false);
        var requests = sp.GetRequiredService<FlowOS.Modules.Leasing.Application.Queries.IHallSeekRepository>();
        var admin = sp.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.AdminResource>>();
        var shared = sp.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.SharedResource>>();
        var weekDays = new[]
        {
            FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekDays.Monday, FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekDays.Tuesday, FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekDays.Wednesday,
            FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekDays.Thursday, FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekDays.Friday, FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekDays.Saturday,
            FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekDays.Sunday,
        };
        foreach (var item in matched)
        {
            var notice = notices.FirstOrDefault(n => n.Id.Value == item.SubjectId);
            if (notice is null || names.GetValueOrDefault(notice.HallId) is not { } hallName)
                continue;

            var request = await requests.FindByIdAsync(notice.RequestId, cancellationToken).ConfigureAwait(false);
            var when = string.Empty;
            if (request is not null)
            {
                var days = string.Join(", ", weekDays.Where(d => request.WhenDays.HasFlag(d)).Select(d => admin[$"HallSeek.Day.{d}"].Value));
                var time = request.WhenTime is { } start
                    ? start.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)
                    : string.Join("/", new[]
                    {
                        (FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekPartsOfDay.Morning, "TimeField.Morning"),
                        (FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekPartsOfDay.Day, "TimeField.Day"),
                        (FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekPartsOfDay.Evening, "TimeField.Evening"),
                    }.Where(p => request.WhenParts.HasFlag(p.Item1)).Select(p => shared[p.Item2].Value));
                when = $"{days} {time}".Trim();
            }

            result[item.Id] = (hallName, when);
        }

        return result;
    }

    // DEC-422 (D52-V3, board ActualContact) — «Запит контактів · Простір Дихання»: the row of a request for the person's contacts names who asks, a space or a teacher (the sheet says what is asked). Who asks is read from the request;
    // a name that cannot be read (an erased teacher, a removed space) leaves the bare «Запит контактів», never a wrong name.
    private static async Task<Dictionary<Guid, string>> ResolveContactAskTitlesAsync(IServiceProvider sp, IReadOnlyList<ActionItemDto> items, CancellationToken cancellationToken)
    {
        var asks = items.Where(i => i is { Type: ActionItemType.ContactAsk, SubjectKind: ActionItemSubjectKind.ContactRequest }).ToList();
        var result = new Dictionary<Guid, string>();
        if (asks.Count == 0)
            return result;

        var requests = sp.GetRequiredService<FlowOS.Modules.Relationships.Application.Queries.IContactRequestRepository>();
        var localizer = sp.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.SharedResource>>();
        foreach (var item in asks)
        {
            var request = await requests.FindAsync(new FlowOS.Modules.Relationships.Domain.ValueObjects.ContactRequestId(item.SubjectId), cancellationToken).ConfigureAwait(false);
            var name = request is null ? string.Empty : await FlowOS.Web.Relationships.ContactAskAnswerClient.AskerNameAsync(sp, request.Asker, cancellationToken).ConfigureAwait(false);
            result[item.Id] = string.IsNullOrWhiteSpace(name) ? localizer["Actual.Actions.ContactAskBare"].Value : string.Format(localizer["Actual.Actions.ContactAsk"].Value, name);
        }

        return result;
    }

    // DEC-257 (#9859, board ActualAccessInvite) — «Доступ · Простір Дихання»: the row of an invitation to administer a space names the SPACE (the sheet names who invites).
    private static async Task<Dictionary<Guid, string>> ResolveSpaceInvitationTitlesAsync(IServiceProvider sp, IReadOnlyList<ActionItemDto> items, CancellationToken cancellationToken)
    {
        var invitations = items.Where(i => i is { Type: ActionItemType.SpaceAccessInvitation, TenantId: not null }).ToList();
        var result = new Dictionary<Guid, string>();
        if (invitations.Count == 0)
            return result;

        var tenants = sp.GetRequiredService<FlowOS.Modules.Platform.Application.Tenants.ITenantRepository>();
        var localizer = sp.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.SharedResource>>();
        foreach (var item in invitations)
        {
            var tenant = await tenants.FindAsync(new TenantId(item.TenantId!.Value), cancellationToken).ConfigureAwait(false);
            if (tenant is not null)
                result[item.Id] = string.Format(localizer["Actual.Actions.SpaceAccess"].Value, tenant.Name);
        }

        return result;
    }

    // #10559 (board DeskActualAlarmUnended): the space an unended alarm is about — with several spaces the row has to say which one.
    private static async Task<Dictionary<Guid, string>> ResolveAlarmSpaceNamesAsync(IServiceProvider sp, IReadOnlyList<ActionItemDto> items, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, string>();
        var unended = items.Where(i => i is { Type: ActionItemType.AlarmUnended, TenantId: not null }).ToList();
        if (unended.Count == 0)
            return result;

        var tenants = sp.GetRequiredService<FlowOS.Modules.Platform.Application.Tenants.ITenantRepository>();
        foreach (var item in unended)
        {
            var tenant = await tenants.FindAsync(new TenantId(item.TenantId!.Value), cancellationToken).ConfigureAwait(false);
            if (tenant is not null)
                result[item.Id] = tenant.Name;
        }

        return result;
    }

    // The registered and the seats of a low-attendance item's class, read when the row is drawn. A null value is a class the space may not see counted: the space gets no count of a confidential class
    // (the same rule the notice keeps), so its row says «мало записаних» alone. A class that is gone is left out and its row keeps the class name.
    private static async Task<Dictionary<Guid, (int Booked, int Capacity)?>> ResolveLowAttendanceCountsAsync(
        IServiceProvider sp, IReadOnlyList<ActionItemDto> items, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, (int Booked, int Capacity)?>();
        var low = items.Where(i => i is { Type: ActionItemType.LowAttendance, SubjectKind: ActionItemSubjectKind.Slot }).ToList();
        if (low.Count == 0)
            return result;

        var slots = sp.GetRequiredService<IScheduleSlotRepository>();
        var booked = sp.GetRequiredService<ISlotBookedCountReader>();
        foreach (var item in low)
        {
            var slotId = new ScheduleSlotId(item.SubjectId);
            if (await slots.FindByIdAsync(slotId, cancellationToken).ConfigureAwait(false) is not { } slot)
                continue;

            result[item.Id] = item.ForSpace && slot.IsConfidential
                ? null
                : (await booked.CountAsync(slotId, cancellationToken).ConfigureAwait(false), slot.Capacity ?? 0);
        }

        return result;
    }

    // #10636: «тривога з HH:MM» reads the moment the space's alarm began from the alarm state itself (the clock the sweeper uses), not from the item's own timestamps. A space no longer in an alarm has no start:
    // the sweeper closes its item within the minute, and the row says no time rather than a wrong one.
    private static async Task<Dictionary<Guid, DateTimeOffset>> ResolveAlarmSinceAsync(IServiceProvider sp, IReadOnlyList<ActionItemDto> items, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, DateTimeOffset>();
        var unended = items.Where(i => i is { Type: ActionItemType.AlarmUnended, TenantId: not null }).ToList();
        if (unended.Count == 0)
            return result;

        var state = await sp.GetRequiredService<FlowOS.Modules.Integrations.Application.AirAlarm.IAlarmStateReader>()
            .ReadAsync(sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<FlowOS.Modules.Integrations.Infrastructure.AirAlarm.AirAlarmOptions>>().Value.ActiveSource, cancellationToken).ConfigureAwait(false);
        var manual = await sp.GetRequiredService<FlowOS.Modules.Integrations.Application.AirAlarm.ISpaceAlarmSourceRepository>().ListManualAsync(cancellationToken).ConfigureAwait(false);
        var tenants = sp.GetRequiredService<FlowOS.Modules.Platform.Application.Tenants.ITenantRepository>();
        var cities = sp.GetRequiredService<FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference>();
        var now = sp.GetRequiredService<TimeProvider>().GetUtcNow();
        foreach (var item in unended)
        {
            var space = new TenantId(item.TenantId!.Value);
            if (await tenants.FindAsync(space, cancellationToken).ConfigureAwait(false) is not { } tenant)
                continue;

            if (FlowOS.Web.Scheduling.SpaceAlarmClock.SinceOf(space, tenant.AddressLocality, manual.Contains(space), state, cities, now) is { } since)
                result[item.Id] = since;
        }

        return result;
    }

    // «Ірина Ш.»: the name and the first letter of the surname.
    internal static string? ShortName(string? first, string? last)
    {
        var f = first?.Trim();
        var l = last?.Trim();
        return string.IsNullOrEmpty(f) ? null : string.IsNullOrEmpty(l) ? f : $"{f} {char.ToUpperInvariant(l[0])}.";
    }

    private static ActionItemRow RowOf(
        ActionItemDto item, Dictionary<Guid, Guid> slotOf, IReadOnlyDictionary<ScheduleSlotId, string> titles,
        Dictionary<Guid, string> requestTitleOf, IReadOnlyDictionary<ScheduleSlotId, DateTimeOffset> starts, Dictionary<Guid, Payer> payerOf) =>
        item.SubjectKind is ActionItemSubjectKind.SlotHostingRequest or ActionItemSubjectKind.SubstitutionRequest
            ? new ActionItemRow(item, requestTitleOf.GetValueOrDefault(item.Id), null, RequestId: item.SubjectId)
            : slotOf.TryGetValue(item.Id, out var slotId) && titles.TryGetValue(new ScheduleSlotId(slotId), out var title)
                ? new ActionItemRow(
                    // The time at the start of an unpaid booking's row is the time of the CLASS; the deadline is in the caption.
                    item.Type is ActionItemType.PaymentAwaiting or ActionItemType.OverSettled or ActionItemType.MergeDoublePaid && starts.TryGetValue(new ScheduleSlotId(slotId), out var start) ? item with { ClassStartsAtUtc = start } : item,
                    title, slotId, PayerName: payerOf.GetValueOrDefault(item.Id)?.Name, OwedKopecks: payerOf.GetValueOrDefault(item.Id)?.OwedKopecks,
                    BookedAtUtc: payerOf.GetValueOrDefault(item.Id)?.BookedAtUtc, OrderAmountKopecks: payerOf.GetValueOrDefault(item.Id)?.OrderAmountKopecks)
                : new ActionItemRow(item, null, null);
}
