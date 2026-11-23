using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;

namespace FlowOS.Tests.Component;

// DEC-377 / #8294, slice 3 — D50 W33-07 as a constant table. One test per approved board (EventFollower, EventOwnerLeads, EventOwnerBooked,
// EventOwnerBookedStudent), then the limits no relation lifts.
public sealed class EventAccessTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 3, 18, 0, 0, TimeSpan.Zero);
    private static readonly EventFacts Plain = new();

    private static PersonOccurrence Of(OccurrenceRelationFlags personal = OccurrenceRelationFlags.None, bool inOwnSpace = false, bool follows = false) =>
        new(Guid.NewGuid(), Start, personal, inOwnSpace, follows);

    // ── board EventFollower: the public view, «Є місця» without a count ───────────────────────────────────────────────────────────

    [Fact]
    public void EventFollower_SeesTheWhereWhoPriceAndWhetherThereIsRoom_NeverACountOrAName()
    {
        var view = EventAccess.For(Of(follows: true), Plain, PersonOccurrenceRoles.Following);

        Assert.Equal(EventField.WhenWhereWho | EventField.Price | EventField.Availability, view.Fields);
        Assert.Equal(EventAction.Book | EventAction.Unfollow, view.Actions);
        Assert.False(view.Shows(EventField.BookedCount));
        Assert.False(view.Shows(EventField.Names));
    }

    [Fact]
    public void AFollowOfAConfidentialClass_ShowsNoCounterAtAll()
    {
        var view = EventAccess.For(Of(follows: true), new EventFacts(Confidential: true), PersonOccurrenceRoles.Following);

        Assert.Equal(EventField.WhenWhereWho | EventField.Price, view.Fields);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void AClosedOrPrivateClass_AndABlockedFollower_SeeNothing(bool notForFollowers, bool blocked)
    {
        var view = EventAccess.For(Of(follows: true), new EventFacts(NotForFollowers: notForFollowers, FollowerBlocked: blocked), PersonOccurrenceRoles.Following);

        Assert.False(view.Visible);
        Assert.Equal(EventField.None, view.Fields);
        Assert.False(view.Allows(EventAction.Book));
    }

    // ── board EventOwnerLeads: the owner leads her own class ──────────────────────────────────────────────────────────────────

    [Fact]
    public void EventOwnerLeads_SeesTheFourNumbersIncludingTheSum_TheNotesAsLeader_AndMayReplaceTheLeader()
    {
        var owner = Of(OccurrenceRelationFlags.Leads, inOwnSpace: true);

        var view = EventAccess.For(owner, Plain);

        Assert.True(view.Shows(EventField.BookedCount | EventField.FirstTimers | EventField.PaymentOfEach | EventField.PaymentSum | EventField.Queue));
        Assert.True(view.Shows(EventField.StudentNote | EventField.Names));
        Assert.True(view.Allows(EventAction.ReplaceLeader));
        Assert.True(view.Allows(EventAction.MessageAll | EventAction.Edit | EventAction.CancelClass));
    }

    // ── boards EventOwnerBooked / EventOwnerBookedStudent: the owner booked a class in her own space ──────────────────────────────

    [Fact]
    public void EventOwnerBooked_UnderAll_SeesTheSpacesView_WithHerOwnBookingOnTop_AndNoNote()
    {
        var owner = Of(OccurrenceRelationFlags.Booked, inOwnSpace: true);

        var view = EventAccess.For(owner, Plain);

        Assert.True(view.Shows(EventField.BookedCount | EventField.Names | EventField.PaymentSum | EventField.BookedFrom));
        Assert.True(view.Shows(EventField.OwnBooking));
        Assert.False(view.Shows(EventField.StudentNote));
        Assert.True(view.Allows(EventAction.CancelOwnBooking | EventAction.ReplaceLeader));
    }

    [Fact]
    public void EventOwnerBookedStudent_UnderAttending_SeesOnlyTheStudentsView_NoNamesNoSum()
    {
        var owner = Of(OccurrenceRelationFlags.Booked, inOwnSpace: true);

        var view = EventAccess.For(owner, Plain, PersonOccurrenceRoles.Attending);

        Assert.True(view.Shows(EventField.BookedCount | EventField.OwnBooking | EventField.WhenWhereWho));
        Assert.False(view.Shows(EventField.Names));
        Assert.False(view.Shows(EventField.PaymentSum));
        Assert.False(view.Allows(EventAction.ReplaceLeader));
        Assert.True(view.Allows(EventAction.CancelOwnBooking));
    }

    // ── the limits no other relation lifts ────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheNoteOfAStudent_IsTheLeadersAlone_NotTheSpaceOwners()
    {
        Assert.True(EventAccess.For(Of(OccurrenceRelationFlags.Leads), Plain).Shows(EventField.StudentNote));
        Assert.False(EventAccess.For(Of(inOwnSpace: true), Plain).Shows(EventField.StudentNote));
    }

    [Fact]
    public void TheOwnerOfAHallRentedToSomeone_SeesOnlyACount_AndMayEndTheRental()
    {
        var view = EventAccess.For(Of(inOwnSpace: true), new EventFacts(RentedOutToOther: true));

        Assert.Equal(EventField.WhenWhereWho | EventField.BookedCount, view.Fields);
        Assert.Equal(EventAction.CancelRental, view.Actions);
    }

    [Fact]
    public void AConfidentialClass_NamesTheStudentsToTheLeaderOnly_TheSpaceSeesACount()
    {
        var confidential = new EventFacts(Confidential: true);

        var leader = EventAccess.For(Of(OccurrenceRelationFlags.Leads), confidential);
        var space = EventAccess.For(Of(inOwnSpace: true), confidential);

        Assert.True(leader.Shows(EventField.Names));
        Assert.False(space.Shows(EventField.Names));
        Assert.False(space.Shows(EventField.PaymentOfEach));
        Assert.True(space.Shows(EventField.BookedCount));
    }

    // #7673 (D52-X10, R3) — a student of a confidential class reads no count of the others and keeps their own booking and queue place; the space has no queue, no money of each and no source; the leader keeps everything.
    [Fact]
    public void AConfidentialClass_TakesTheCountFromAStudent_AndTheQueueAndTheMoneyFromTheSpace_NeverFromTheLeader()
    {
        var confidential = new EventFacts(Confidential: true);

        var student = EventAccess.For(Of(OccurrenceRelationFlags.Booked), confidential);
        var queued = EventAccess.For(Of(OccurrenceRelationFlags.Waitlisted), confidential);
        var space = EventAccess.For(Of(inOwnSpace: true), confidential);
        var leader = EventAccess.For(Of(OccurrenceRelationFlags.Leads), confidential);

        Assert.False(student.Shows(EventField.BookedCount));
        Assert.True(student.Shows(EventField.OwnBooking));
        Assert.True(queued.Shows(EventField.OwnQueuePlace));
        Assert.False(space.Shows(EventField.Queue));
        Assert.False(space.Shows(EventField.PaymentSum));
        Assert.False(space.Shows(EventField.BookedFrom));
        Assert.True(space.Shows(EventField.BookedCount));
        Assert.True(leader.Shows(EventField.BookedCount));
        Assert.True(leader.Shows(EventField.Queue));
    }

    [Fact]
    public void AnOrdinaryClass_KeepsTheStudentsCountAndTheSpacesQueue()
    {
        Assert.True(EventAccess.For(Of(OccurrenceRelationFlags.Booked), Plain).Shows(EventField.BookedCount));
        Assert.True(EventAccess.For(Of(inOwnSpace: true), Plain).Shows(EventField.Queue));
    }

    [Fact]
    public void AnOwnerWhoLeadsAConfidentialClassInHerOwnSpace_StillSeesTheNames_AsTheLeader()
    {
        var view = EventAccess.For(Of(OccurrenceRelationFlags.Leads, inOwnSpace: true), new EventFacts(Confidential: true));

        Assert.True(view.Shows(EventField.Names));
    }

    [Fact]
    public void AStudentInTheQueue_SeesTheirPlaceAndMayLeave_NothingOfTheOthers()
    {
        var view = EventAccess.For(Of(OccurrenceRelationFlags.Waitlisted), Plain);

        Assert.Equal(EventField.WhenWhereWho | EventField.OwnQueuePlace, view.Fields);
        Assert.Equal(EventAction.LeaveQueue, view.Actions);
    }

    [Fact]
    public void AFollowDoesNotAddToAnOwnRelation_AndNoRelationAtAll_IsNotVisible()
    {
        var bookedAndFollowed = EventAccess.For(Of(OccurrenceRelationFlags.Booked, follows: true), Plain, PersonOccurrenceRoles.Attending | PersonOccurrenceRoles.Following);
        var nothing = EventAccess.For(Of(), Plain);

        Assert.False(bookedAndFollowed.Allows(EventAction.Book));
        Assert.False(nothing.Visible);
    }

    [Fact]
    public void ARelationTheFilterLeavesOut_GivesNoView()
    {
        var view = EventAccess.For(Of(OccurrenceRelationFlags.Leads), Plain, PersonOccurrenceRoles.Attending);

        Assert.False(view.Visible);
    }
}
