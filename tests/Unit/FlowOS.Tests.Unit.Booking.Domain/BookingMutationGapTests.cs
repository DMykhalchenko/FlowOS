// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Domain;

// #8671 — survivors of the first Stryker.NET run on the Booking domain (#8992): guards, boundaries and event
// descriptions the suite never pinned, so removing the line or moving the operator left every test green.
// Each test below fails when its mutant is applied. The waitlist survivors are not here (the #8781 stack).
public sealed class BookingMutationGapTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset BookedAt = new(2026, 11, 2, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ClassStart = new(2026, 11, 2, 18, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Window = TimeSpan.FromHours(2);
    private static readonly DateTimeOffset Deadline = ClassStart - Window;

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

    private static BookingAggregate ConfirmedBooking()
    {
        var booking = BookingAggregate.Create(
            Tenant, ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: ClassStart, nowUtc: BookedAt);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, nowUtc: BookedAt);
        return booking;
    }

    [Fact]
    public void Cancel_OnACancelledBooking_IsASilentNoOp_AndRaisesNothingTwice()
    {
        var booking = ConfirmedBooking();
        booking.Cancel(BookedAt, ClassStart, Window, "client_request");

        booking.Cancel(ClassStart.AddHours(1), ClassStart, Window, "reschedule");

        var cancelled = Assert.Single(booking.DomainEvents.OfType<BookingCancelled>());
        Assert.Equal("client_request", cancelled.ReasonCode);
        Assert.Equal(BookedAt, booking.CancelledAtUtc);
        Assert.Equal("client_request", booking.CancellationReasonCode);
    }

    [Fact]
    public void Cancel_AtTheExactDeadline_StillSucceeds()
    {
        var booking = ConfirmedBooking();

        booking.Cancel(Deadline, ClassStart, Window, "client_request");

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.False(booking.DomainEvents.OfType<BookingCancelled>().Single().WithoutRefund);
    }

    [Fact]
    public void Cancel_OneTickAfterTheDeadline_IsRefused()
    {
        var booking = ConfirmedBooking();

        var ex = Assert.Throws<InvalidOperationException>(
            () => booking.Cancel(Deadline.AddTicks(1), ClassStart, Window, "client_request"));

        Assert.Equal("booking.cancellation_window_expired", ex.Message);
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
    }

    [Fact]
    public void Cancel_AfterTheWindowWhenAllowed_AtTheExactClassStart_IsRefusedAsStarted()
    {
        var booking = ConfirmedBooking();

        var ex = Assert.Throws<InvalidOperationException>(
            () => booking.Cancel(ClassStart, ClassStart, Window, "client_request", allowAfterWindowWithoutRefund: true));

        Assert.Equal("booking.class_already_started", ex.Message);
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
    }

    [Fact]
    public void Cancel_AfterTheWindowWhenAllowed_OneTickBeforeTheClassStart_SucceedsWithoutRefund()
    {
        var booking = ConfirmedBooking();

        booking.Cancel(ClassStart.AddTicks(-1), ClassStart, Window, "client_request", allowAfterWindowWithoutRefund: true);

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.True(booking.DomainEvents.OfType<BookingCancelled>().Single().WithoutRefund);
    }

    [Fact]
    public void CancelledWithoutRefund_IsTrueOnlyForALateCancellationRaisedInThisUnitOfWork()
    {
        var late = ConfirmedBooking();
        var plain = ConfirmedBooking();
        var untouched = ConfirmedBooking();

        late.Cancel(Deadline.AddMinutes(1), ClassStart, Window, "client_request", allowAfterWindowWithoutRefund: true);
        plain.Cancel(Deadline, ClassStart, Window, "client_request", allowAfterWindowWithoutRefund: true);

        Assert.True(late.CancelledWithoutRefund);
        Assert.False(plain.CancelledWithoutRefund);
        Assert.False(untouched.CancelledWithoutRefund);
    }

    [Fact]
    public void MarkOnlineJoined_ReturnsTrueOnTheFirstJoinAndFalseOnARepeat()
    {
        var booking = ConfirmedBooking();

        var first = booking.MarkOnlineJoined(BookedAt.AddHours(8));
        var repeat = booking.MarkOnlineJoined(BookedAt.AddHours(9));

        Assert.True(first);
        Assert.False(repeat);
    }

    [Fact]
    public void ForAClientSubject_TheKeyIsRefusedWithoutATenant_AndKeptWithOne()
    {
        var client = ClientId.New();

        var ex = Assert.Throws<InvalidOperationException>(
            () => BookingSubject.OfClient(client).ToPersonalDataSubject(tenantOfPlace: null));
        var subject = BookingSubject.OfClient(client).ToPersonalDataSubject(Tenant);

        Assert.Equal("booking.client_subject_requires_tenant", ex.Message);
        Assert.Equal(PersonalDataSubjectKind.Client, subject.Kind);
        Assert.Equal(Tenant, subject.TenantId);
        Assert.Equal(client.Value, subject.Id);
    }

    [Fact]
    public void ForAnActorSubject_ThePersonalDataSubjectIsTheActor_WhateverTheTenantOfThePlace()
    {
        var actor = PlatformActorId.New();

        var inAHall = BookingSubject.OfActor(actor).ToPersonalDataSubject(Tenant);
        var venueless = BookingSubject.OfActor(actor).ToPersonalDataSubject(tenantOfPlace: null);

        Assert.Equal(PersonalDataSubjectKind.Actor, inAHall.Kind);
        Assert.Equal(actor.Value, inAHall.Id);
        Assert.Null(inAHall.TenantId);
        Assert.Equal(PersonalDataSubjectKind.Actor, venueless.Kind);
        Assert.Equal(actor.Value, venueless.Id);
    }

    [Fact]
    public void TheReasonCodes_AreTheLiteralsConsumersMatchOn()
    {
        Assert.Equal("class_cancelled", BookingCancellationReasons.ClassCancelled);
        Assert.Equal("walk_in_admission_failed", BookingCancellationReasons.WalkInAdmissionFailed);
        Assert.Equal("moved_online", BookingCancellationReasons.MovedOnline);
        Assert.Equal("other", BookingCancellationReasons.Other);
    }

    [Theory]
    [InlineData("class_cancelled")]
    [InlineData("walk_in_admission_failed")]
    [InlineData("moved_online")]
    [InlineData("other")]
    [InlineData("client_request")]
    [InlineData("reschedule")]
    [InlineData("host_transfer")]
    [InlineData("host_added_in_error")]
    [InlineData("payment_expired")]
    [InlineData("payment_failed")]
    [InlineData("payment_never_started")]
    public void IsSystemCode_IsTrueForEveryCodeTheSystemWrites(string code) =>
        Assert.True(BookingCancellationReasons.IsSystemCode(code));

    [Theory]
    [InlineData("коліно болить")]
    [InlineData("Client_Request")]
    [InlineData("")]
    [InlineData(null)]
    public void IsSystemCode_IsFalseForTextAPersonTyped_AndIsCaseSensitive(string? text) =>
        Assert.False(BookingCancellationReasons.IsSystemCode(text));

    [Fact]
    public void ATypedCancellationReason_IsKeptOnTheBooking_AndTheEventCarriesOnlyOther()
    {
        var booking = ConfirmedBooking();

        booking.Cancel(BookedAt, ClassStart, Window, "  коліно болить  ");

        var cancelled = booking.DomainEvents.OfType<BookingCancelled>().Single();
        Assert.Equal("коліно болить", booking.CancellationReasonCode);
        Assert.Equal(BookingCancellationReasons.Other, cancelled.ReasonCode);
        Assert.Equal("коліно болить", cancelled.ReasonText);
    }

    [Fact]
    public void BookingCreated_DescribesItself()
    {
        var bookingId = BookingId.New();
        var slotId = SlotId.New();
        var client = ClientId.New();
        var evt = new BookingCreated(Tenant, bookingId, BookingSubject.OfClient(client), slotId, BookedAt);

        var described = Describe(evt);

        Assert.Equal("booking.booking", described.Section);
        Assert.Equal(PersonalDataSubject.Client(Tenant, client.Value), described.Subject);
        Assert.Equal(
            new Dictionary<string, string?>
            {
                ["booking_id"] = bookingId.Value.ToString(),
                ["slot_id"] = slotId.Value.ToString(),
                ["status"] = "Created",
                ["occurred_at"] = BookedAt.ToString("O"),
            },
            described.Fields);
    }

    [Theory]
    [InlineData(true, "true")]
    [InlineData(false, "false")]
    public void BookingConfirmed_DescribesItself(bool isTrial, string expected)
    {
        var bookingId = BookingId.New();
        var slotId = SlotId.New();
        var client = ClientId.New();
        var evt = new BookingConfirmed(Tenant, bookingId, BookingSubject.OfClient(client), slotId, null, isTrial, BookedAt);

        var described = Describe(evt);

        Assert.Equal("booking.booking", described.Section);
        Assert.Equal(PersonalDataSubject.Client(Tenant, client.Value), described.Subject);
        Assert.Equal(
            new Dictionary<string, string?>
            {
                ["booking_id"] = bookingId.Value.ToString(),
                ["slot_id"] = slotId.Value.ToString(),
                ["status"] = "Confirmed",
                ["is_trial"] = expected,
                ["occurred_at"] = BookedAt.ToString("O"),
            },
            described.Fields);
    }

    [Fact]
    public void BookingCancelled_DescribesItself_WithTheTypedTextAsTheReason()
    {
        var bookingId = BookingId.New();
        var slotId = SlotId.New();
        var client = ClientId.New();
        var typed = new BookingCancelled(
            Tenant, bookingId, BookingSubject.OfClient(client), slotId, BookedAt, BookingCancellationReasons.Other, false, "коліно болить");
        var coded = new BookingCancelled(
            Tenant, bookingId, BookingSubject.OfClient(client), slotId, BookedAt, "client_request");

        var describedTyped = Describe(typed);
        var describedCoded = Describe(coded);

        Assert.Equal("booking.booking", describedTyped.Section);
        Assert.Equal(PersonalDataSubject.Client(Tenant, client.Value), describedTyped.Subject);
        Assert.Equal(
            new Dictionary<string, string?>
            {
                ["booking_id"] = bookingId.Value.ToString(),
                ["slot_id"] = slotId.Value.ToString(),
                ["status"] = "Cancelled",
                ["reason_code"] = "other",
                ["reason"] = "коліно болить",
                ["occurred_at"] = BookedAt.ToString("O"),
            },
            describedTyped.Fields);
        Assert.Equal("client_request", describedCoded.Fields["reason_code"]);
        Assert.Equal("client_request", describedCoded.Fields["reason"]);
    }

    [Theory]
    [InlineData("коліно", true, "коліно")]
    [InlineData(null, true, "set")]
    [InlineData(null, false, "cleared")]
    public void BookingStudentNoteSet_DescribesItself(string? note, bool hasNote, string expectedNote)
    {
        var bookingId = BookingId.New();
        var slotId = SlotId.New();
        var client = ClientId.New();
        var evt = new BookingStudentNoteSet(Tenant, bookingId, BookingSubject.OfClient(client), slotId, BookedAt, hasNote, note);

        var described = Describe(evt);

        Assert.Equal("booking.student_note", described.Section);
        Assert.Equal(PersonalDataSubject.Client(Tenant, client.Value), described.Subject);
        Assert.Equal(
            new Dictionary<string, string?>
            {
                ["booking_id"] = bookingId.Value.ToString(),
                ["slot_id"] = slotId.Value.ToString(),
                ["note"] = expectedNote,
                ["occurred_at"] = BookedAt.ToString("O"),
            },
            described.Fields);
    }

    [Theory]
    [InlineData(true, "true")]
    [InlineData(false, "false")]
    public void TrialClassClaimed_DescribesItself(bool discounted, string expected)
    {
        var bookingId = BookingId.New();
        var slotId = SlotId.New();
        var client = ClientId.New();
        var evt = new TrialClassClaimed(Tenant, bookingId, BookingSubject.OfClient(client), slotId, BookedAt, discounted);

        var described = Describe(evt);

        Assert.Equal("booking.trial", described.Section);
        Assert.Equal(PersonalDataSubject.Client(Tenant, client.Value), described.Subject);
        Assert.Equal(
            new Dictionary<string, string?>
            {
                ["booking_id"] = bookingId.Value.ToString(),
                ["slot_id"] = slotId.Value.ToString(),
                ["is_discounted"] = expected,
                ["occurred_at"] = BookedAt.ToString("O"),
            },
            described.Fields);
    }

    [Fact]
    public void OnlineJoined_DescribesItself()
    {
        var bookingId = BookingId.New();
        var slotId = SlotId.New();
        var actor = PlatformActorId.New();
        var evt = new OnlineJoined(null, bookingId, BookingSubject.OfActor(actor), slotId, ClassStart);

        var described = Describe(evt);

        Assert.Equal("booking.booking", described.Section);
        Assert.Equal(PersonalDataSubject.Actor(actor), described.Subject);
        Assert.Equal(
            new Dictionary<string, string?>
            {
                ["booking_id"] = bookingId.Value.ToString(),
                ["slot_id"] = slotId.Value.ToString(),
                ["status"] = "OnlineJoined",
                ["joined_at"] = ClassStart.ToString("O"),
            },
            described.Fields);
    }

    public static TheoryData<string, Func<BookingSubject, SlotId, object>> VenuelessEvents => new()
    {
        { nameof(BookingCreated), (s, slot) => new BookingCreated(null, BookingId.New(), s, slot, BookedAt) },
        { nameof(BookingConfirmed), (s, slot) => new BookingConfirmed(null, BookingId.New(), s, slot, null, false, BookedAt) },
        { nameof(BookingCancelled), (s, slot) => new BookingCancelled(null, BookingId.New(), s, slot, BookedAt, "client_request") },
        { nameof(BookingStudentNoteSet), (s, slot) => new BookingStudentNoteSet(null, BookingId.New(), s, slot, BookedAt, true) },
        { nameof(TrialClassClaimed), (s, slot) => new TrialClassClaimed(null, BookingId.New(), s, slot, BookedAt) },
        { nameof(OnlineJoined), (s, slot) => new OnlineJoined(null, BookingId.New(), s, slot, BookedAt) },
    };

    [Theory]
    [MemberData(nameof(VenuelessEvents))]
    public void AVenuelessEvent_TheTenantAccessorNamesItsOwnKey(string _, Func<BookingSubject, SlotId, object> make)
    {
        var evt = make(BookingSubject.OfActor(PlatformActorId.New()), SlotId.New());

        var ex = Assert.Throws<InvalidOperationException>(() => TenantOf(evt));

        Assert.Equal("booking.tenant_id_not_applicable_for_platform_subject", ex.Message);
    }

    [Fact]
    public void TheClientKeyOfAnEvent_IsTheClientForAClientSubject_AndAbsentForAnActor()
    {
        var client = ClientId.New();
        var slot = SlotId.New();
        var forClient = BookingSubject.OfClient(client);
        var forActor = BookingSubject.OfActor(PlatformActorId.New());

        Assert.Equal(client, new BookingCreated(Tenant, BookingId.New(), forClient, slot, BookedAt).ClientIdOrNull);
        Assert.Equal(client, new BookingConfirmed(Tenant, BookingId.New(), forClient, slot, null, false, BookedAt).ClientIdOrNull);
        Assert.Equal(client, new BookingCancelled(Tenant, BookingId.New(), forClient, slot, BookedAt, "client_request").ClientIdOrNull);
        Assert.Equal(client, new BookingStudentNoteSet(Tenant, BookingId.New(), forClient, slot, BookedAt, true).ClientIdOrNull);

        Assert.Null(new BookingCreated(null, BookingId.New(), forActor, slot, BookedAt).ClientIdOrNull);
        Assert.Null(new BookingConfirmed(null, BookingId.New(), forActor, slot, null, false, BookedAt).ClientIdOrNull);
        Assert.Null(new BookingCancelled(null, BookingId.New(), forActor, slot, BookedAt, "client_request").ClientIdOrNull);
        Assert.Null(new BookingStudentNoteSet(null, BookingId.New(), forActor, slot, BookedAt, true).ClientIdOrNull);
    }

    [Fact]
    public void Settings_Create_RecordsTheTenantAndTheMoment()
    {
        var tenant = TenantId.New();

        var settings = BookingWidgetSettings.Create(tenant, BookedAt);

        Assert.Equal(tenant, settings.TenantId);
        Assert.Equal(BookedAt, settings.UpdatedAt);
    }

    [Theory]
    [InlineData("#ffffff", "#000000", 21.0)]
    [InlineData("#050505", "#000000", 1.030353)]
    [InlineData("#0a0a0a", "#000000", 1.0607054)]
    [InlineData("#808080", "#000000", 5.31721)]
    [InlineData("#ff0000", "#000000", 5.252)]
    [InlineData("#00ff00", "#000000", 15.304)]
    [InlineData("#0000ff", "#000000", 2.444)]
    public void Contrast_IsTheWcagRatioOfTheRelativeLuminances(string a, string b, double expected)
    {
        Assert.Equal(expected, WidgetColour.Contrast(a, b), precision: 4);
        Assert.Equal(expected, WidgetColour.Contrast(b, a), precision: 4);
    }

    [Theory]
    [InlineData("#9a9a9a", WidgetColour.DarkInk)]
    [InlineData("#505050", WidgetColour.LightInk)]
    public void Colour_TakesTheInkThatReadsBetter(string hex, string ink)
    {
        var colour = WidgetColour.Parse(hex);

        Assert.Equal(ink, colour.InkHex);
        Assert.Equal(hex, colour.Hex);
    }

    [Fact]
    public void Origin_Parse_AcceptsALabelOfExactlySixtyThreeCharacters_AndADigitNine()
    {
        var label = new string('a', 63);

        Assert.Equal($"https://{label}.example", WidgetOrigin.Parse($"https://{label}.example").Value);
        Assert.Equal("https://studio9.example", WidgetOrigin.Parse("https://studio9.example").Value);
        Assert.Equal("https://a-9z.example", WidgetOrigin.Parse("https://a-9z.example").Value);
    }

    [Theory]
    [InlineData("https://studio-.example")]
    [InlineData("https://-.example")]
    [InlineData("https://studio..example")]
    [InlineData("https://stu_dio.example")]
    [InlineData("https://studio.-example")]
    public void Origin_Parse_RefusesALabelThatIsNotPlainDns(string raw)
    {
        var error = Assert.Throws<InvalidOperationException>(() => WidgetOrigin.Parse(raw));

        Assert.Equal(WidgetOrigin.InvalidError, error.Message);
    }

    private static TenantId TenantOf(object evt) => evt switch
    {
        BookingCreated e => e.TenantId,
        BookingConfirmed e => e.TenantId,
        BookingCancelled e => e.TenantId,
        BookingStudentNoteSet e => e.TenantId,
        TrialClassClaimed e => e.TenantId,
        OnlineJoined e => e.TenantId,
        _ => throw new ArgumentOutOfRangeException(nameof(evt)),
    };
}
