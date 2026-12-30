// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Web.Billing;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Memberships;
using FlowOS.Web.Payments;
using FlowOS.Web.Profile;
using FlowOS.Web.Shell;

namespace FlowOS.Web.Notifications.ActionItems;

/// <summary>
/// «Потребує дії» for a reader that is not a page of the host (#13856): the rows «Актуальне» gathers, in its order, each with where a press leads.
/// The stored actions are the list; whatever is read beside them and fails is left out, as the page leaves it out.
/// </summary>
internal sealed class MyActionsClient(
    IActionItemsClient actions,
    IStudentBookingClient bookings,
    IBookingPaymentMarkClient payments,
    ITrustReflectionSource reflections,
    IStudentMembershipsClient memberships,
    IProCardMissingRowClient cardMissing,
    IOnlinePaymentLimitReminderClient limits,
    IProfileReminderClient profiles,
    IPersonPrincipalReader principals,
    INeedsActionRows words,
    IReleaseFlagGate releases,
    TimeProvider clock,
    ILogger<MyActionsClient> logger) : IMyActionsClient
{
    // The page of the web that has the sheets of these rows.
    private const string ActualRoute = "/me/feed";

    private const string Confirmed = nameof(FlowOS.Modules.Booking.Domain.Entities.BookingStatus.Confirmed);

    public async Task<IReadOnlyList<MyAction>> GetAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var stored = await actions.GetOpenAsync(actor.Value, cancellationToken);
        var booked = await ReadAsync("bookings", () => ReadBookedAsync(actor, cancellationToken));
        var closed = releases.IsEnabled(ReleaseFlags.FeedReflectionRow)
            ? await ReadAsync("reflections", () => reflections.GetAsync(actor, now - ActOccurrence.ReflectionWindow, now.AddDays(1)))
            : [];
        var ending = await ReadAsync("memberships", async () => MembershipEnding.Of(await memberships.GetMineAsync(actor, cancellationToken)));

        return
        [
            .. closed.OfType<TrustReflectionFeedItem>().Select(r => words.Of(r) with { Href = $"/me/close/{r.OccurrenceId}", ReflectOn = r.OccurrenceId }),
            .. OwnUnpaidActions.MergeInto(stored, booked, now, CultureInfo.CurrentUICulture).Select(Complete),
            .. ending.Select(words.Of),
            .. await ReadAsync("reminders", () => ReadRemindersAsync(actor, cancellationToken)),
        ];
    }

    private async Task<IReadOnlyList<IEventFeedItem>> ReadBookedAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        var upcoming = (await bookings.GetUpcomingBookingsAsync(actor, cancellationToken)).Where(b => b.Status == Confirmed).ToList();
        var paid = await payments.ReadManyAsync([.. upcoming.Select(b => (new TenantId(b.TenantId), b.BookingId, b.MembershipId.HasValue))], cancellationToken);
        return [.. upcoming.Select(b => StudentBookingRow.From(b, paid.FactsFor(b.BookingId)))];
    }

    // The rows that ask about a role of the person, on the claims a sign-in gives them.
    private async Task<IReadOnlyList<MyAction>> ReadRemindersAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        if (await principals.ReadAsync(actor) is not { } person)
            return [];

        var card = await cardMissing.GetAsync(person, cancellationToken);
        return
        [
            .. card is null ? [] : new[] { words.Of(card) },
            .. (await limits.GetAsync(person, actor, cancellationToken)).Select(words.Of),
            .. (await profiles.GetAsync(person, actor, cancellationToken)).Select(words.Of),
        ];
    }

    private async Task<IReadOnlyList<T>> ReadAsync<T>(string what, Func<Task<IReadOnlyList<T>>> read)
    {
        try
        {
            return await read();
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogWarning(e, "«Потребує дії» is answered without its {What}.", what);
            return [];
        }
    }

    private MyAction Complete(ActionItemRow row)
    {
        var said = words.Of(row);
        return ActionItemSheets.KindOf(row) switch
        {
            ActionItemSheetKind.None => said,
            ActionItemSheetKind.Class when IsForAGuest(row) => said with { ClassId = row.SlotId },
            ActionItemSheetKind.Class => said with { Href = NotificationTarget.ForEvent(row.SlotId!.Value) },
            ActionItemSheetKind.HallSeekMatch => said with { Href = ActionItemSheets.HallSeekMatchHref(row.Item.SubjectId) },
            _ => said with { Href = ActualRoute },
        };
    }

    // The classes a person comes to: their own booking, a place kept for them, a class that matches their request. The rest are classes they lead, and joining a meeting is the web's.
    private static bool IsForAGuest(ActionItemRow row) =>
        !row.Item.ForSpace && row.Item.Type is (ActionItemType.PaymentAwaiting or ActionItemType.TakeSeat or ActionItemType.SeekMatch or ActionItemType.LeaderChanged);
}
