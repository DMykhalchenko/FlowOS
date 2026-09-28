// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Web.Feed;
using FlowOS.Web.Notifications;

namespace FlowOS.Tests.Component;

// #6257 — a feed cell's count is its reader's unread notifications, placed on the cell their card deep-links
// to (docs/ui/components/FlowFeedGroupBar/spec.md → *A count is UNREAD*).
public sealed class FeedNotificationCellsTests
{
    private static readonly Guid Studio = Guid.NewGuid();
    private static readonly Guid OtherStudio = Guid.NewGuid();

    private static UnreadNotificationRef N(string template, string correlation, Guid? tenant = null, string? route = null) =>
        new(Guid.NewGuid(), tenant ?? Studio, template, correlation, route);

    private static readonly string BookingsRoute = NotificationTarget.ForBookingHost(BookingHostRecipientKind.TenantHost, Guid.NewGuid(), Guid.NewGuid());
    private static readonly string InstructorRoute = NotificationTarget.ForBookingHost(BookingHostRecipientKind.LinkedInstructor, Guid.NewGuid(), Guid.NewGuid());

    [Fact]
    public void ANotificationCountsOnTheCellItsCardOpens()
    {
        var booking = Guid.NewGuid().ToString();
        var payment = Guid.NewGuid().ToString();
        IReadOnlyList<UnreadNotificationRef> unread =
        [
            N("booking.host_notified", booking, route: BookingsRoute),
            N("payment.host_received", payment),
            N("payment.host_refund_owed", Guid.NewGuid().ToString()),
        ];

        var counts = FeedNotificationCells.Counts(
            [FeedGroupPolicy.BookingsId, FeedGroupPolicy.PaymentsId, FeedGroupPolicy.ClientsId], unread, Studio);

        Assert.Equal(1, counts[FeedGroupPolicy.BookingsId]);
        Assert.Equal(2, counts[FeedGroupPolicy.PaymentsId]);
        // A cell nothing notifies about is absent, never a zero.
        Assert.False(counts.ContainsKey(FeedGroupPolicy.ClientsId));
    }

    // One booking, three channels and a later cancellation: four rows, one thing to read.
    [Fact]
    public void OneSubject_CountsOnce_HoweverManyRowsItHas()
    {
        var booking = Guid.NewGuid().ToString();
        IReadOnlyList<UnreadNotificationRef> unread =
        [
            N("booking.host_notified", booking, route: BookingsRoute),
            N("booking.host_notified", booking, route: BookingsRoute),
            N("booking.host_notified", booking, route: BookingsRoute),
            N("booking.host_cancelled", booking, route: BookingsRoute),
        ];

        Assert.Equal(1, FeedNotificationCells.Counts([FeedGroupPolicy.BookingsId], unread, Studio)[FeedGroupPolicy.BookingsId]);
    }

    // A card that opens no feed cell (a collaboration invite → /practitioner/collaborations) counts under the
    // bell only.
    [Fact]
    public void ANotificationThatOpensNoCell_CountsNowhere()
    {
        IReadOnlyList<UnreadNotificationRef> unread = [N("collaboration.invited", Guid.NewGuid().ToString())];

        Assert.Empty(FeedNotificationCells.Counts([FeedGroupPolicy.BookingsId, FeedGroupPolicy.PaymentsId], unread, Studio));
    }

    // An attendance registration is keyed "{occurrence}:{participant}" — no row carries that id, so opening a
    // row could never read it; it counts under the bell alone, even though its card opens «Бронювання».
    [Fact]
    public void ANotificationNoRowCanRead_CountsNowhere_EvenWhenItsCardOpensACell()
    {
        IReadOnlyList<UnreadNotificationRef> unread =
            [N("attendance.host_registered_participant", $"{Guid.NewGuid()}:actor:{Guid.NewGuid()}", route: BookingsRoute)];

        Assert.Empty(FeedNotificationCells.Counts([FeedGroupPolicy.BookingsId], unread, Studio));
    }

    // A host who teaches their own class is its linked instructor, so the booking card routes them to
    // the class's own event page (#6345) — but the booking is still in their studio's «Бронювання», and counts there.
    // A collaborating instructor's copy from ANOTHER studio does not.
    [Fact]
    public void ABookingCountsOnItsStudiosBookings_WhoeverTheCardWasRoutedTo()
    {
        IReadOnlyList<UnreadNotificationRef> unread =
        [
            N("booking.host_notified", Guid.NewGuid().ToString(), Studio, InstructorRoute),
            N("booking.host_notified", Guid.NewGuid().ToString(), OtherStudio, InstructorRoute),
        ];

        Assert.Equal(1, FeedNotificationCells.Counts([FeedGroupPolicy.BookingsId], unread, Studio)[FeedGroupPolicy.BookingsId]);
    }

    [Fact]
    public void ATenantScopedCell_CountsOnlyItsOwnStudiosNotifications()
    {
        IReadOnlyList<UnreadNotificationRef> unread =
        [
            N("payment.host_received", Guid.NewGuid().ToString(), OtherStudio),
        ];

        Assert.Empty(FeedNotificationCells.Counts([FeedGroupPolicy.PaymentsId], unread, Studio));
        Assert.Empty(FeedNotificationCells.Counts([FeedGroupPolicy.PaymentsId], unread, tenantId: null));
    }

    // «Оренда залів» (a sub-view of «Студії» since #6296) is the practitioner's across every venue, and the
    // offer is written under the OFFERING studio's tenant — so it counts whatever tenant the reader stands
    // in, including none. The badge rolls up onto the PARENT cell id.
    [Fact]
    public void LeasedHalls_CountsAcrossVenues_EvenWithNoTenant()
    {
        IReadOnlyList<UnreadNotificationRef> unread =
        [
            N("lease.proposed", Guid.NewGuid().ToString(), OtherStudio,
                $"/me/feed?group={FeedGroupPolicy.StudioRelationsId}&view={FeedGroupPolicy.ViewLeases}"),
        ];

        Assert.Equal(1, FeedNotificationCells.Counts([FeedGroupPolicy.StudioRelationsId], unread, tenantId: null)[FeedGroupPolicy.StudioRelationsId]);
    }

    [Fact]
    public void OpeningARow_ClearsEveryNotificationAboutIt_AndNoOther()
    {
        var row = Guid.NewGuid();
        IReadOnlyList<UnreadNotificationRef> unread =
        [
            N("booking.host_notified", row.ToString(), route: BookingsRoute),
            N("booking.host_cancelled", row.ToString(), route: BookingsRoute),
            N("booking.host_notified", Guid.NewGuid().ToString(), route: BookingsRoute),
            N("booking.reminder.upcoming", $"{row}:H24"),
        ];

        Assert.Equal(2, FeedNotificationCells.ForRow(row, unread).Count);
    }

    [Theory]
    [InlineData("/me/feed?group=payments", "payments")]
    [InlineData("/me/feed?group=bookings&x=1", "bookings")]
    [InlineData("/me/feed", null)]
    [InlineData("/practitioner/schedule", null)]
    [InlineData("/me/event/7c9e6679-7425-40de-944b-e07fc1f90ae7", null)]
    [InlineData(null, null)]
    public void FeedGroupOf_IsTheInverseOfTheFeedRoute(string? route, string? expected)
        => Assert.Equal(expected, NotificationTarget.FeedGroupOf(route));
}
