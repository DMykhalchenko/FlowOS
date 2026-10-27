using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Domain;

// #7675 / DEC-355 item 11 — the note the student writes at the booking for the leader of the class.
public sealed class BookingStudentNoteTests
{
    private static BookingAggregate AConfirmedBooking()
    {
        var booking = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddDays(1), nowUtc: DateTimeOffset.UtcNow);
        booking.Confirm(remainingCapacity: 1, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        booking.ClearDomainEvents();
        return booking;
    }

    [Fact]
    public void ANewBooking_HasNoNote()
    {
        Assert.Null(AConfirmedBooking().StudentNote);
    }

    [Fact]
    public void TheNote_IsTrimmed_AndRaisesOneEvent()
    {
        var booking = AConfirmedBooking();

        booking.SetStudentNote("  Після травми коліна — без глибоких випадів  ", DateTimeOffset.UtcNow);

        Assert.Equal("Після травми коліна — без глибоких випадів", booking.StudentNote);
        var set = Assert.IsType<BookingStudentNoteSet>(Assert.Single(booking.DomainEvents));
        Assert.True(set.HasNote);
    }

    [Fact]
    public void TheSameNoteAgain_RaisesNothing()
    {
        var booking = AConfirmedBooking();
        booking.SetStudentNote("коліно", DateTimeOffset.UtcNow);
        booking.ClearDomainEvents();

        booking.SetStudentNote(" коліно ", DateTimeOffset.UtcNow);

        Assert.Empty(booking.DomainEvents);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AnEmptyNote_ClearsIt_AndSaysSo(string? empty)
    {
        var booking = AConfirmedBooking();
        booking.SetStudentNote("коліно", DateTimeOffset.UtcNow);
        booking.ClearDomainEvents();

        booking.SetStudentNote(empty, DateTimeOffset.UtcNow);

        Assert.Null(booking.StudentNote);
        Assert.False(Assert.IsType<BookingStudentNoteSet>(Assert.Single(booking.DomainEvents)).HasNote);
    }

    [Fact]
    public void FiveHundredCharacters_Fit_FiveHundredAndOne_DoNot()
    {
        var booking = AConfirmedBooking();

        booking.SetStudentNote(new string('я', BookingAggregate.MaxStudentNoteLength), DateTimeOffset.UtcNow);
        var ex = Assert.Throws<InvalidOperationException>(() =>
            booking.SetStudentNote(new string('я', BookingAggregate.MaxStudentNoteLength + 1), DateTimeOffset.UtcNow));

        Assert.Equal("booking.student_note_too_long", ex.Message);
        Assert.Equal(BookingAggregate.MaxStudentNoteLength, booking.StudentNote!.Length);
    }

    [Fact]
    public void ACancelledBooking_TakesNoNote()
    {
        var booking = AConfirmedBooking();
        booking.Cancel(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1), TimeSpan.FromHours(1), "client.cancel");

        var ex = Assert.Throws<InvalidOperationException>(() => booking.SetStudentNote("коліно", DateTimeOffset.UtcNow));

        Assert.Equal("booking.student_note_not_allowed", ex.Message);
    }

    [Fact]
    public void Erasing_RemovesTheText_WithoutRecordingAnything()
    {
        var booking = AConfirmedBooking();
        booking.SetStudentNote("коліно", DateTimeOffset.UtcNow);
        booking.ClearDomainEvents();

        booking.ErasePersonalNote();

        Assert.Null(booking.StudentNote);
        Assert.Empty(booking.DomainEvents);
    }

    // The text is in the export and NOT in the outbox log: the log is never edited, and a note in it would be a
    // copy the erasure cannot reach.
    [Fact]
    public void TheEvent_DescribesTheTextForTheExport_ButSerialisesWithoutIt()
    {
        var booking = AConfirmedBooking();
        booking.SetStudentNote("вагітність, 20 тиждень", DateTimeOffset.UtcNow);
        var set = Assert.IsType<BookingStudentNoteSet>(Assert.Single(booking.DomainEvents));

        var recorder = new Recorder();
        set.Describe(recorder);
        var json = JsonSerializer.Serialize(set, set.GetType());

        Assert.Equal("booking.student_note", recorder.Section);
        Assert.Equal("вагітність, 20 тиждень", recorder.Fields["note"]);
        Assert.Equal(PersonalDataSubjectKind.Client, recorder.Subject.Kind);
        Assert.DoesNotContain("вагітність", json);
        Assert.Contains("\"HasNote\":true", json);
    }

    private sealed class Recorder : IPersonalDataWriter, IPersonalDataRecord
    {
        public PersonalDataSubject Subject { get; private set; }
        public string Section { get; private set; } = string.Empty;
        public Dictionary<string, string?> Fields { get; } = new(StringComparer.Ordinal);

        public IPersonalDataRecord About(PersonalDataSubject subject, string section)
        {
            Subject = subject;
            Section = section;
            return this;
        }

        public IPersonalDataRecord Field(string name, string? value)
        {
            Fields[name] = value;
            return this;
        }

        public IPersonalDataRecord Field(string name, DateTimeOffset value) => Field(name, value.ToString("O"));
    }
}
