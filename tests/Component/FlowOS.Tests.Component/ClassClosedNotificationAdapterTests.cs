using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.CRM;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

/// <summary>
/// #3164 — the email door for a CONFIRMED BOOKER WHO NEVER GOT A PART. The #3145 handler tests prove the
/// seal hands the port its parts; this proves the port ALSO reaches the slot's confirmed bookers who hold
/// no part (an auto-opened class that timed out, #3142, has no student parts) — and reaches nobody it
/// should not: an unconfirmed, erased, or unlinked booking is not a person to prompt to /me/close.
/// </summary>
public sealed class ClassClosedNotificationAdapterTests
{
    private static readonly TenantId Tenant = TenantId.New();

    // Every recipient the adapter actually asked to notify, captured off the real RequestNotificationHandler
    // (channelConfigured/deferral are only flags on the row — TryAddAsync runs for every recipient).
    private static IClassClosedNotificationPort BuildWith(
        IReadOnlyList<BookingDto> slotBookings,
        IReadOnlyDictionary<Guid, ClientDto?> clients,
        out List<string> notified,
        bool bookingsThrow = false)
    {
        var captured = new List<string>();
        notified = captured;

        var bookingClient = Substitute.For<IBookingAdminClient>();
        if (bookingsThrow)
            bookingClient.GetSlotBookingsAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
                .Returns<IReadOnlyList<BookingDto>>(_ => throw new InvalidOperationException("boom"));
        else
            bookingClient.GetSlotBookingsAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
                .Returns(slotBookings);

        var crm = Substitute.For<ICrmAdminClient>();
        crm.GetClientAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult(clients.TryGetValue(ci.ArgAt<Guid>(1), out var c) ? c : null));

        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci => { captured.Add(ci.ArgAt<NotificationRequest>(0).RecipientRef); return Task.FromResult(true); });

        var request = new RequestNotificationHandler(
            notifications,
            ExplicitEmailOptIn.Preferences(),
            ExplicitEmailOptIn.PlatformPreferences(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        var services = new ServiceCollection();
        services.AddSingleton(request);
        services.AddSingleton(bookingClient);
        services.AddSingleton(crm);
        var provider = services.BuildServiceProvider();

        return (IClassClosedNotificationPort)Activator.CreateInstance(
            typeof(FlowOS.Web.Adapters.ClassClosedNotificationAdapter),
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<FlowOS.Web.Adapters.ClassClosedNotificationAdapter>.Instance)!;
    }

    private static BookingDto ABooking(Guid clientId, string status) => new(
        Guid.NewGuid(), FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind.Client, clientId, Guid.NewGuid(), status,
        DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null, null);

    private static ClientDto AClient(Guid id, Guid? linkedActor, bool erased = false) =>
        new(id, "A", "Client", "a@example.com", null, "Active", GdprConsentGiven: true, IsErased: erased,
            PrivateNote: null, LinkedActorId: linkedActor);

    // Everyone holding a part counts as Present here unless the test says otherwise: these tests are about
    // WHO is reached, and the Present-co-participant gate (#6849) has its own tests below.
    private static Task Notify(IClassClosedNotificationPort port, params Guid[] participantActorIds) =>
        port.NotifyClosedAsync(
            Tenant, Guid.NewGuid(), Guid.NewGuid(), participantActorIds, [.. participantActorIds, Guid.NewGuid()], CancellationToken.None);

    [Fact]
    public async Task ANoPartConfirmedBooker_IsPromptedToTheClosingForm()
    {
        // The #3164 case: an auto-opened+timed-out class has only a Host part, so a booked student holds no
        // part and is absent from participantActorIds — yet must still be reached.
        var bookerActor = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var hostActor = Guid.NewGuid();

        var port = BuildWith(
            [ABooking(clientId, "Confirmed")],
            new Dictionary<Guid, ClientDto?> { [clientId] = AClient(clientId, bookerActor) },
            out var notified);

        await Notify(port, hostActor); // only the host part exists

        Assert.Contains($"actor:{bookerActor}", notified);
        Assert.Contains($"actor:{hostActor}", notified);
    }

    // #12681 — a teacher's class in a rented hall: a student's own booking is prompted by its own account, and the studio client beside it still is.
    [Fact]
    public async Task AStudentsOwnBooking_IsPromptedByItsAccount_AndTheClientBesideItStillIs()
    {
        var ownActor = Guid.NewGuid();
        var bookerActor = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var own = ABooking(Guid.NewGuid(), "Confirmed") with
        {
            SubjectKind = FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind.PlatformActor,
            SubjectId = ownActor,
        };

        var port = BuildWith(
            [own, ABooking(clientId, "Confirmed")],
            new Dictionary<Guid, ClientDto?> { [clientId] = AClient(clientId, bookerActor) },
            out var notified);

        await Notify(port, Guid.NewGuid());

        Assert.Contains($"actor:{ownActor}", notified);
        Assert.Contains($"actor:{bookerActor}", notified);
    }

    [Fact]
    public async Task AnUnconfirmedBooking_IsNotPrompted()
    {
        var clientId = Guid.NewGuid();
        var actor = Guid.NewGuid();

        var port = BuildWith(
            [ABooking(clientId, "Requested")],
            new Dictionary<Guid, ClientDto?> { [clientId] = AClient(clientId, actor) },
            out var notified);

        await Notify(port); // no parts at all

        Assert.DoesNotContain($"actor:{actor}", notified);
    }

    [Fact]
    public async Task AnErasedClient_IsNotPrompted()
    {
        var clientId = Guid.NewGuid();
        var actor = Guid.NewGuid();

        var port = BuildWith(
            [ABooking(clientId, "Confirmed")],
            new Dictionary<Guid, ClientDto?> { [clientId] = AClient(clientId, actor, erased: true) },
            out var notified);

        await Notify(port);

        Assert.DoesNotContain($"actor:{actor}", notified);
    }

    [Fact]
    public async Task AnUnlinkedClient_HasNoActorToPrompt()
    {
        // A studio-held client with no platform account holds no /me/close and no way to self-attest.
        var clientId = Guid.NewGuid();

        var port = BuildWith(
            [ABooking(clientId, "Confirmed")],
            new Dictionary<Guid, ClientDto?> { [clientId] = AClient(clientId, linkedActor: null) },
            out var notified);

        await Notify(port);

        Assert.Empty(notified);
    }

    [Fact]
    public async Task ABookerWhoWasAlsoPresent_IsPromptedExactlyOnce()
    {
        // A present booker is BOTH a part-holder (participantActorIds) and a confirmed booker — the union
        // must de-duplicate, or the correlation-idempotency is the only thing standing between them and two
        // emails for one class.
        var actor = Guid.NewGuid();
        var clientId = Guid.NewGuid();

        var port = BuildWith(
            [ABooking(clientId, "Confirmed")],
            new Dictionary<Guid, ClientDto?> { [clientId] = AClient(clientId, actor) },
            out var notified);

        await Notify(port, actor); // same actor is a part-holder AND the booker

        Assert.Equal(1, notified.Count(r => r == $"actor:{actor}"));
    }

    [Fact]
    public async Task ParticipantsAreStillPrompted_WhenThereAreNoBookings()
    {
        // Regression: the host/teacher/present students the seal already knew about are unaffected.
        var host = Guid.NewGuid();
        var student = Guid.NewGuid();

        var port = BuildWith([], new Dictionary<Guid, ClientDto?>(), out var notified);

        await Notify(port, host, student);

        Assert.Contains($"actor:{host}", notified);
        Assert.Contains($"actor:{student}", notified);
    }

    [Fact]
    public async Task WhenBookerResolutionFails_ParticipantsAreStillPrompted()
    {
        // The seal is already durable — a failure to resolve bookers must degrade to prompting the parts,
        // never throw back into the seal path.
        var host = Guid.NewGuid();

        var port = BuildWith([], new Dictionary<Guid, ClientDto?>(), out var notified, bookingsThrow: true);

        await Notify(port, host); // must not throw

        Assert.Contains($"actor:{host}", notified);
    }

    // #6849 — trust changes only for an event that ended AND had participants. A teacher alone at their own
    // class (the owner's «Хатха-йога · демо» with 0 attendees) was emailed a form with nobody to choose.
    [Fact]
    public async Task ATeacherAloneAtTheirClass_IsNotPrompted()
    {
        var teacher = Guid.NewGuid();
        var port = BuildWith([], new Dictionary<Guid, ClientDto?>(), out var notified);

        await port.NotifyClosedAsync(Tenant, Guid.NewGuid(), Guid.NewGuid(), [teacher], [teacher], CancellationToken.None);

        Assert.Empty(notified);
    }

    [Fact]
    public async Task AClassNobodyAttended_PromptsNoOne()
    {
        var teacher = Guid.NewGuid();
        var port = BuildWith([], new Dictionary<Guid, ClientDto?>(), out var notified);

        await port.NotifyClosedAsync(Tenant, Guid.NewGuid(), Guid.NewGuid(), [teacher], [], CancellationToken.None);

        Assert.Empty(notified);
    }

    [Fact]
    public async Task OnlyRecipientsWithAPresentCoParticipant_ArePrompted()
    {
        // Teacher and one student were present; an absent part-holder is still prompted (the student/teacher
        // are Present co-participants for them), and each Present one has the OTHER.
        var teacher = Guid.NewGuid();
        var student = Guid.NewGuid();
        var absent = Guid.NewGuid();
        var port = BuildWith([], new Dictionary<Guid, ClientDto?>(), out var notified);

        await port.NotifyClosedAsync(Tenant, Guid.NewGuid(), Guid.NewGuid(), [teacher, student, absent], [teacher, student], CancellationToken.None);

        Assert.Contains($"actor:{teacher}", notified);
        Assert.Contains($"actor:{student}", notified);
        Assert.Contains($"actor:{absent}", notified);
    }

    // #5599 — the notification this adapter requests used to carry no destination at all, so a class-closed
    // email had nothing to route the reader into the trust step with (page-canon's whole reason a bell
    // notification links anywhere; AGENTS.md → Required Content Contract).
    [Fact]
    public async Task NotifyClosedAsync_CarriesTargetRouteToTheOccurrencesTrustStep()
    {
        var host = Guid.NewGuid();
        var occurrenceId = Guid.NewGuid();
        var capturedParameters = new List<IReadOnlyDictionary<string, string>>();

        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci => { capturedParameters.Add(ci.ArgAt<NotificationRequest>(0).Parameters); return Task.FromResult(true); });

        var request = new RequestNotificationHandler(
            notifications,
            ExplicitEmailOptIn.Preferences(),
            ExplicitEmailOptIn.PlatformPreferences(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        var bookingClient = Substitute.For<IBookingAdminClient>();
        bookingClient.GetSlotBookingsAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns<IReadOnlyList<BookingDto>>([]);

        var services = new ServiceCollection();
        services.AddSingleton(request);
        services.AddSingleton(bookingClient);
        services.AddSingleton(Substitute.For<ICrmAdminClient>());
        var provider = services.BuildServiceProvider();

        var port = (IClassClosedNotificationPort)Activator.CreateInstance(
            typeof(FlowOS.Web.Adapters.ClassClosedNotificationAdapter),
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<FlowOS.Web.Adapters.ClassClosedNotificationAdapter>.Instance)!;

        await port.NotifyClosedAsync(Tenant, occurrenceId, Guid.NewGuid(), [host], [host, Guid.NewGuid()], CancellationToken.None);

        var parameters = Assert.Single(capturedParameters);
        Assert.Equal($"/me/close/{occurrenceId}", parameters[NotificationParameterKeys.TargetRoute]);
    }
}
