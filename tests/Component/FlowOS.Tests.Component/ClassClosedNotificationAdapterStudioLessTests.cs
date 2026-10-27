// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// DEC-366 / the studio-less notifications chain, slice (e) — the closed-class prompt of a class with no studio. The people are the occurrence's parts
// plus the CONFIRMED bookings of the slot, whose subject IS the person (a venue-less booking has no CRM client); the prompt goes to each by `actor:`,
// with no tenant, in the teacher's name, under the same presence rule as a studio class (#6849). The studio class is covered by
// ClassClosedNotificationAdapterTests; nothing here changes it.
public sealed class ClassClosedNotificationAdapterStudioLessTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 18, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Teacher = Guid.NewGuid();
    private static readonly Guid OccurrenceId = Guid.NewGuid();

    private sealed class FakeSenderNames(string? name) : IStudioLessSenderNameResolver
    {
        public Task<string?> ResolveAsync(PlatformActorId teacher, CancellationToken cancellationToken) => Task.FromResult(name);
    }

    private static BookingAggregate Confirmed(Guid actor, Guid slot)
    {
        var booking = BookingAggregate.CreateForVenuelessEvent(
            new PlatformActorId(actor), new BookingSlotId(slot), bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: Now.AddDays(1), nowUtc: Now);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
        return booking;
    }

    private static BookingAggregate Cancelled(Guid actor, Guid slot)
    {
        var booking = Confirmed(actor, slot);
        booking.CancelBecauseClassCancelled(Now);
        return booking;
    }

    private static (IClassClosedNotificationPort Port, List<NotificationRequest> Requests) Build(
        IReadOnlyList<BookingAggregate> bookings, string? teacherName = "Олена Марчук", bool bookingsThrow = false, bool occurrenceMissing = false)
    {
        var requests = new List<NotificationRequest>();

        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId?>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci => { requests.Add(ci.ArgAt<NotificationRequest>(0)); return Task.FromResult(true); });
        var request = new RequestNotificationHandler(
            notifications,
            Substitute.For<INotificationPreferenceRepository>(),
            Substitute.For<IPlatformNotificationPreferenceRepository>(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        var bookingRepository = Substitute.For<IBookingRepository>();
        if (bookingsThrow)
            bookingRepository.GetBySlotIdsAsync(Arg.Any<IReadOnlyCollection<BookingSlotId>>(), Arg.Any<CancellationToken>())
                .Returns<IReadOnlyList<BookingAggregate>>(_ => throw new InvalidOperationException("boom"));
        else
            bookingRepository.GetBySlotIdsAsync(Arg.Any<IReadOnlyCollection<BookingSlotId>>(), Arg.Any<CancellationToken>()).Returns(bookings);

        var occurrence = ActOccurrence.OpenOnSchedule(null, new SlotId(Guid.NewGuid()), TrustSubjectRef.From(new PlatformActorId(Teacher)), Now);
        var occurrences = Substitute.For<IActOccurrenceRepository>();
        occurrences.FindAsync(Arg.Any<ActOccurrenceId>(), Arg.Any<TenantId?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ActOccurrence?>(occurrenceMissing ? null : occurrence));

        var services = new ServiceCollection()
            .AddSingleton(request)
            .AddSingleton(new GetBookingsForSlotsQueryHandler(bookingRepository))
            .AddSingleton(occurrences)
            .AddSingleton<IStudioLessSenderNameResolver>(new FakeSenderNames(teacherName))
            .BuildServiceProvider();

        var port = (IClassClosedNotificationPort)Activator.CreateInstance(
            typeof(FlowOS.Web.Adapters.ClassClosedNotificationAdapter),
            services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<FlowOS.Web.Adapters.ClassClosedNotificationAdapter>.Instance)!;

        return (port, requests);
    }

    [Fact]
    public async Task ThePartsAndTheConfirmedBookers_AreNotified_ByActor_WithNoTenant_InTheTeachersName_AndACancelledBookerIsNot()
    {
        var present = Guid.NewGuid();
        var booker = Guid.NewGuid();
        var cancelledBooker = Guid.NewGuid();
        var slot = Guid.NewGuid();
        var (port, requests) = Build([Confirmed(booker, slot), Cancelled(cancelledBooker, slot)]);

        await port.NotifyClosedAsync(
            tenantId: null, OccurrenceId, slot, participantActorIds: [Teacher, present], presentActorIds: [Teacher, present], CancellationToken.None);

        Assert.Equal(
            new[] { $"actor:{Teacher}", $"actor:{present}", $"actor:{booker}" }.Order(),
            requests.Select(r => r.RecipientRef).Order());
        Assert.All(requests, r =>
        {
            Assert.Null(r.TenantIdOrNull);
            Assert.Equal("attendance.class.closed", r.TemplateKey);
            Assert.Equal(OccurrenceId.ToString(), r.CorrelationKey);
            Assert.Equal($"/me/close/{OccurrenceId}", r.Parameters[NotificationParameterKeys.TargetRoute]);
            Assert.Equal("1", r.Parameters[NotificationParameterKeys.SenderIsTeacher]);
            Assert.Equal("Олена Марчук", r.Parameters[NotificationParameterKeys.SenderName]);
        });
        Assert.DoesNotContain(requests, r => r.RecipientRef == $"actor:{cancelledBooker}");
    }

    // The presence rule is the studio's (#6849): a teacher alone at their own class has nobody to reflect on, so nobody is prompted.
    [Fact]
    public async Task ATeacherAloneAtTheirOwnClass_PromptsNobody()
    {
        var (port, requests) = Build([]);

        await port.NotifyClosedAsync(null, OccurrenceId, Guid.NewGuid(), [Teacher], [Teacher], CancellationToken.None);

        Assert.Empty(requests);
    }

    // Best effort, as in a studio: the seal is durable, so a failed read of the bookings degrades to prompting the parts only — and never throws.
    [Fact]
    public async Task WhenTheBookingsCannotBeRead_ThePartsAreStillPrompted()
    {
        var present = Guid.NewGuid();
        var (port, requests) = Build([], bookingsThrow: true);

        await port.NotifyClosedAsync(null, OccurrenceId, Guid.NewGuid(), [Teacher, present], [Teacher, present], CancellationToken.None);

        Assert.Equal(2, requests.Count);
    }

    // No teacher's name found: the prompt is still sent in the teacher's name, with no name to lie with (the sender falls back at send time).
    [Fact]
    public async Task WhenNoNameIsFound_ThePromptStillGoes_MarkedAsTheTeachers_WithoutAName()
    {
        var present = Guid.NewGuid();
        var (port, requests) = Build([], teacherName: null);

        await port.NotifyClosedAsync(null, OccurrenceId, Guid.NewGuid(), [Teacher, present], [Teacher, present], CancellationToken.None);

        Assert.All(requests, r =>
        {
            Assert.Equal("1", r.Parameters[NotificationParameterKeys.SenderIsTeacher]);
            Assert.False(r.Parameters.ContainsKey(NotificationParameterKeys.SenderName));
        });
        Assert.NotEmpty(requests);
    }
}
