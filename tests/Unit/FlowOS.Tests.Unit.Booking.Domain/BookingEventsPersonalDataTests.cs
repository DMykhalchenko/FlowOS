using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Booking.Domain;

// #4618. What each event says about itself, checked against the contract rather than against the
// projection — this project sees the Domain layer only, deliberately, and the description is a domain
// concern. A recording writer is all the sink has to be for that.
public class BookingEventsPersonalDataTests
{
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

    private static Recorder Describe(ICarriesPersonalData evt)
    {
        var recorder = new Recorder();
        evt.Describe(recorder);
        return recorder;
    }

    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly ClientId Client = new(Guid.NewGuid());

    [Fact]
    public void BookingCreated_IsAboutTheClientInItsOwnTenant()
    {
        var evt = new BookingCreated(Tenant, new BookingId(Guid.NewGuid()), BookingSubject.OfClient(Client), new SlotId(Guid.NewGuid()), DateTimeOffset.UtcNow);

        var described = Describe(evt);

        Assert.Equal(PersonalDataSubjectKind.Client, described.Subject.Kind);
        Assert.Equal(Client.Value, described.Subject.Id);
        Assert.Equal(Tenant, described.Subject.TenantId);
        Assert.Equal("booking.booking", described.Section);
        Assert.Equal("Created", described.Fields["status"]);
    }

    // The three booking states share one section on purpose: they are the same fact about the same
    // person at three moments, and an export that filed them apart would read as three unrelated things.
    [Theory]
    [InlineData("Confirmed")]
    [InlineData("Cancelled")]
    public void BookingLifecycleEvents_ShareOneSectionAndNameTheirState(string expectedStatus)
    {
        var bookingId = new BookingId(Guid.NewGuid());
        var slotId = new SlotId(Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;

        ICarriesPersonalData evt = expectedStatus == "Confirmed"
            ? new BookingConfirmed(Tenant, bookingId, BookingSubject.OfClient(Client), slotId, MembershipId: null, IsTrial: false, now)
            : new BookingCancelled(Tenant, bookingId, BookingSubject.OfClient(Client), slotId, now, "client_requested");

        var described = Describe(evt);

        Assert.Equal("booking.booking", described.Section);
        Assert.Equal(expectedStatus, described.Fields["status"]);
        Assert.Equal(bookingId.Value.ToString(), described.Fields["booking_id"]);
    }

    [Fact]
    public void WaitlistEvents_FileUnderTheirOwnSection()
    {
        var entryId = new WaitlistEntryId(Guid.NewGuid());
        var described = Describe(new WaitlistEntryCreated(Tenant, entryId, Client, new SlotId(Guid.NewGuid()), 3, DateTimeOffset.UtcNow));

        Assert.Equal("booking.waitlist", described.Section);
        Assert.Equal(entryId.Value.ToString(), described.Fields["entry_id"]);
    }

    // Every describing event must name a subject that can actually be filed. A default subject is data
    // about nobody, which the interceptor drops — silently, and correctly, which is exactly why it must
    // not be reachable from an event that meant to say something.
    [Fact]
    public void EveryDescribingBookingEvent_NamesAResolvableSubject()
    {
        var slotId = new SlotId(Guid.NewGuid());
        var bookingId = new BookingId(Guid.NewGuid());
        var entryId = new WaitlistEntryId(Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;

        ICarriesPersonalData[] events =
        [
            new BookingCreated(Tenant, bookingId, BookingSubject.OfClient(Client), slotId, now),
            new BookingConfirmed(Tenant, bookingId, BookingSubject.OfClient(Client), slotId, null, false, now),
            new BookingCancelled(Tenant, bookingId, BookingSubject.OfClient(Client), slotId, now, "client_requested"),
            new TrialClassClaimed(Tenant, bookingId, BookingSubject.OfClient(Client), slotId, now),
            new WaitlistEntryCreated(Tenant, entryId, Client, slotId, 1, now),
            new WaitlistPromoted(Tenant, entryId, Client, slotId, now, now.AddHours(2)),
            new WaitlistPromotionExpired(Tenant, entryId, Client, slotId, bookingId, now),
            new WaitlistPromotionAccepted(Tenant, entryId, Client, slotId, now),
            new WaitlistPromotionDeclined(Tenant, entryId, Client, slotId, bookingId, now),
        ];

        Assert.All(events, e =>
        {
            var described = Describe(e);
            Assert.False(described.Subject.IsUnknown);
            Assert.NotEmpty(described.Section);
            Assert.NotEmpty(described.Fields);
        });
    }

    // #7480 — a practitioner's class in a rented hall carries the hall's tenant AND the student's PlatformActor. Every
    // event describes that person as the Actor; keyed by the tenant it would file them as a studio Client of a hall
    // that holds no CRM record for them, in the hall's export and out of reach of an account erasure.
    [Fact]
    public void ARentedHallBooking_DescribesEveryEventAboutTheActor_NeverAStudioClient()
    {
        var student = FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New();
        var start = new DateTimeOffset(2030, 1, 8, 10, 0, 0, TimeSpan.Zero);
        var now = start.AddDays(-3);
        var booking = FlowOS.Modules.Booking.Domain.Entities.Booking.CreateForActorOnTenantSlot(
            student, Tenant, new SlotId(Guid.NewGuid()), slotOwnerIsPractitioner: true, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: start, nowUtc: now);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        booking.SetStudentNote("коліно", now);
        booking.Cancel(now, start, TimeSpan.FromHours(1), "client_request");

        var described = booking.DomainEvents.OfType<ICarriesPersonalData>().Select(Describe).ToList();

        Assert.True(described.Count >= 4);
        Assert.All(described, d =>
        {
            Assert.Equal(PersonalDataSubjectKind.Actor, d.Subject.Kind);
            Assert.Equal(student.Value, d.Subject.Id);
            Assert.Null(d.Subject.TenantId);
        });
    }
}
