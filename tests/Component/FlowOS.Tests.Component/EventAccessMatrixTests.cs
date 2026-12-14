using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;

namespace FlowOS.Tests.Component;

// #7681 row 6 — D50 §2 «7 ролей × що видно» as a matrix: every role against every column, written out cell by cell and independent of EventAccess's own flags,
// so a cell that moves turns a named row red. The columns are the ten of the rule (W33-07) plus the ones the table keeps besides them (price, availability, the sum, own booking, own place).
// The expectations are read from decisions-D50-event-facets.md §1–§2 and docs/ui/redesign/audit-d46-d50-unmeasured-2026-12-13.md row 6, not from the code under test.
public sealed class EventAccessMatrixTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 20, 18, 0, 0, TimeSpan.Zero);

    private const EventField Where = EventField.WhenWhereWho;
    private const EventField PublicFields = EventField.WhenWhereWho | EventField.Price | EventField.Availability;

    private static PersonOccurrence Of(OccurrenceRelationFlags personal = OccurrenceRelationFlags.None, bool inOwnSpace = false, bool follows = false) =>
        new(Guid.NewGuid(), Start, personal, inOwnSpace, follows);

    public static TheoryData<string, EventField, EventAction> Ordinary => new()
    {
        {
            "leader",
            PublicFields | EventField.BookedCount | EventField.Names | EventField.FirstTimers | EventField.PaymentOfEach | EventField.StudentNote | EventField.PhoneIfConsented | EventField.Queue,
            EventAction.MessageAll | EventAction.Edit | EventAction.CancelClass | EventAction.ReportLeaderCannotCome
        },
        {
            "space",
            PublicFields | EventField.BookedCount | EventField.Names | EventField.FirstTimers | EventField.PaymentOfEach | EventField.PaymentSum | EventField.PhoneIfConsented | EventField.BookedFrom | EventField.Queue,
            EventAction.MessageAll | EventAction.Edit | EventAction.ReplaceLeader | EventAction.CancelClass
        },
        {
            "leader and space",
            PublicFields | EventField.BookedCount | EventField.Names | EventField.FirstTimers | EventField.PaymentOfEach | EventField.PaymentSum | EventField.StudentNote | EventField.PhoneIfConsented | EventField.BookedFrom | EventField.Queue,
            EventAction.MessageAll | EventAction.Edit | EventAction.ReplaceLeader | EventAction.CancelClass | EventAction.ReportLeaderCannotCome
        },
        { "hall owner, class rented out", Where | EventField.BookedCount, EventAction.CancelRental },
        { "student booked", Where | EventField.Price | EventField.BookedCount | EventField.OwnBooking, EventAction.CancelOwnBooking | EventAction.MessageLeader },
        { "student in the queue", Where | EventField.OwnQueuePlace, EventAction.LeaveQueue },
        { "guest or follower", PublicFields, EventAction.Book | EventAction.Unfollow },
    };

    public static TheoryData<string, EventField, EventAction> Confidential => new()
    {
        {
            "leader",
            PublicFields | EventField.BookedCount | EventField.Names | EventField.FirstTimers | EventField.PaymentOfEach | EventField.StudentNote | EventField.PhoneIfConsented | EventField.Queue,
            EventAction.MessageAll | EventAction.Edit | EventAction.CancelClass | EventAction.ReportLeaderCannotCome
        },
        { "space", PublicFields | EventField.BookedCount, EventAction.MessageAll | EventAction.Edit | EventAction.ReplaceLeader | EventAction.CancelClass },
        { "hall owner, class rented out", Where | EventField.BookedCount, EventAction.CancelRental },
        { "student booked", Where | EventField.Price | EventField.OwnBooking, EventAction.CancelOwnBooking | EventAction.MessageLeader },
        { "student in the queue", Where | EventField.OwnQueuePlace, EventAction.LeaveQueue },
        { "guest or follower", Where | EventField.Price, EventAction.Book | EventAction.Unfollow },
    };

    private static EventView Read(string role, EventFacts facts) => role switch
    {
        "leader" => EventAccess.For(Of(OccurrenceRelationFlags.Leads), facts),
        "space" => EventAccess.For(Of(inOwnSpace: true), facts),
        "leader and space" => EventAccess.For(Of(OccurrenceRelationFlags.Leads, inOwnSpace: true), facts),
        "hall owner, class rented out" => EventAccess.For(Of(inOwnSpace: true), facts with { RentedOutToOther = true }),
        "student booked" => EventAccess.For(Of(OccurrenceRelationFlags.Booked), facts),
        "student in the queue" => EventAccess.For(Of(OccurrenceRelationFlags.Waitlisted), facts),
        "guest or follower" => EventAccess.For(Of(follows: true), facts, PersonOccurrenceRoles.Following),
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, null),
    };

    [Theory]
    [MemberData(nameof(Ordinary))]
    public void AnOrdinaryClass_ShowsEachRoleExactlyItsCells(string role, EventField fields, EventAction actions)
    {
        var view = Read(role, new EventFacts());

        Assert.True(view.Visible);
        Assert.Equal(fields, view.Fields);
        Assert.Equal(actions, view.Actions);
    }

    [Theory]
    [MemberData(nameof(Confidential))]
    public void AConfidentialClass_ShowsEachRoleExactlyItsCells(string role, EventField fields, EventAction actions)
    {
        var view = Read(role, new EventFacts(Confidential: true));

        Assert.True(view.Visible);
        Assert.Equal(fields, view.Fields);
        Assert.Equal(actions, view.Actions);
    }

    [Fact]
    public void ThePlatformOperator_HasNoRelationToAClass_AndSeesNoCell()
    {
        var view = EventAccess.For(Of(), new EventFacts());

        Assert.False(view.Visible);
        Assert.Equal(EventField.None, view.Fields);
        Assert.Equal(EventAction.None, view.Actions);
    }

    [Theory]
    [InlineData("leader", true)]
    [InlineData("leader and space", true)]
    [InlineData("space", false)]
    [InlineData("hall owner, class rented out", false)]
    [InlineData("student booked", false)]
    [InlineData("student in the queue", false)]
    [InlineData("guest or follower", false)]
    public void TheStudentsNote_IsTheLeadersAlone(string role, bool mayRead)
    {
        Assert.Equal(mayRead, Read(role, new EventFacts()).Shows(EventField.StudentNote));
    }

    [Theory]
    [InlineData("leader and space")]
    [InlineData("space")]
    [InlineData("student booked")]
    [InlineData("student in the queue")]
    [InlineData("guest or follower")]
    [InlineData("hall owner, class rented out")]
    public void NoRoleButTheLeader_NamesTheStudentsOfAConfidentialClass(string role)
    {
        var view = Read(role, new EventFacts(Confidential: true));

        Assert.Equal(role == "leader and space", view.Shows(EventField.Names));
    }
}
