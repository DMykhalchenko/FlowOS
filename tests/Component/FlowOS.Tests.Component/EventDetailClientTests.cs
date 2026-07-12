using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;

namespace FlowOS.Tests.Component;

// #1965 — a confirmed booking raises a NotificationRequest (Telegram channel, "client:<guid>"
// RecipientRef — the twin of CollaborationClient.InviteAsync/#2325, but the real Telegram-routable
// shape rather than #2325's Email fallback, since a booking's client IS a real CRM client). A real
// RequestNotificationHandler is wired here (not a double) so assertions exercise the actual command
// shape it persists, matching CollaborationClientTests' convention.
public sealed class EventDetailClientTests
{
    [Fact]
    public async Task RegisterAsync_Confirmed_RaisesBookingConfirmedNotification_TelegramChannelClientRef()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var slots = new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId));
        var clients = new FakeClientRepository();
        var bookings = new FakeBookingRepository();
        var notifications = new FakeNotificationRepository();

        var client = BuildClient(slots, clients, bookings, notifications);

        var outcome = await client.RegisterAsync(slotId.Value, actorId, "student@example.com", BookingPayTiming.PayAfter, CancellationToken.None);

        Assert.Equal(RegisterOutcome.Booked, outcome);
        var request = Assert.Single(notifications.Added);
        Assert.Equal(tenantId, request.TenantId);
        Assert.Equal(NotificationChannel.Telegram, request.Channel);
        Assert.Equal("booking.confirmed", request.TemplateKey);
        var resolvedClient = Assert.Single(clients.Added);
        Assert.Equal($"client:{resolvedClient.Id.Value}", request.RecipientRef);
        var booking = Assert.Single(bookings.Added);
        Assert.Equal(booking.Id.Value.ToString(), request.CorrelationKey);
    }

    // The booking itself is the valuable primary action; a notification-request failure (e.g. the
    // Notifications module's own dependencies misbehaving) must never break or roll it back.
    [Fact]
    public async Task RegisterAsync_NotificationRequestThrows_BookingStillSucceeds()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var slots = new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId));
        var bookings = new FakeBookingRepository();

        var client = BuildClient(slots, new FakeClientRepository(), bookings, new ThrowingNotificationRepository());

        var outcome = await client.RegisterAsync(slotId.Value, actorId, "student@example.com", BookingPayTiming.PayAfter, CancellationToken.None);

        Assert.Equal(RegisterOutcome.Booked, outcome);
        Assert.Single(bookings.Added);
    }

    [Fact]
    public async Task RegisterAsync_SlotFull_ReturnsFailed_NoNotificationRaised()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var slots = new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId, capacity: 1));
        var bookings = new FakeBookingRepository { ConfirmedCountForSlot = 1 };
        var notifications = new FakeNotificationRepository();

        var client = BuildClient(slots, new FakeClientRepository(), bookings, notifications);

        var outcome = await client.RegisterAsync(slotId.Value, actorId, "student@example.com", BookingPayTiming.PayAfter, CancellationToken.None);

        Assert.Equal(RegisterOutcome.Failed, outcome);
        Assert.Empty(notifications.Added);
    }

    private static ScheduleSlot SeedSlot(TenantId tenantId, ScheduleSlotId slotId, int capacity = 10)
    {
        var slot = ScheduleSlot.Create(
            tenantId, "Vinyasa Flow", new TimeRange(DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1)), capacity, "Vinyasa", HallId.New());
        SetId(slot, slotId);
        return slot;
    }

    // ScheduleSlot.Create() always mints a fresh Id — reflection sets it to the id this test seeded
    // the repository under, so FindByIdAsync(slotId) actually finds it. Test-only; no production path
    // needs to override an aggregate's identity.
    private static void SetId(ScheduleSlot slot, ScheduleSlotId id)
    {
        typeof(ScheduleSlot).GetProperty(nameof(ScheduleSlot.Id))!.SetValue(slot, id);
    }

    private static EventDetailClient BuildClient(
        IScheduleSlotRepository slots,
        IClientRepository clients,
        IBookingRepository bookings,
        INotificationRepository notifications) => new(
        new GetEventDetailHandler(slots, new ThrowingStudioInstructorRepository(), new ThrowingHallRepository()),
        bookings,
        new ThrowingTenantRepository(),
        new ResolveOrCreateLinkedClientHandler(clients),
        new CreateBookingHandler(bookings),
        new JoinWaitlistHandler(new ThrowingWaitlistRepository(), bookings),
        clients,
        new CancelBookingHandler(bookings),
        new RequestNotificationHandler(notifications, new FakeNotificationPreferenceRepository()),
        NullLogger<EventDetailClient>.Instance);

    private sealed class FakeScheduleSlotRepository(ScheduleSlot seeded) : IScheduleSlotRepository
    {
        public Task<ScheduleSlot?> FindAsync(ScheduleSlotId id, TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleSlot?> FindByIdAsync(ScheduleSlotId id, CancellationToken ct) => Task.FromResult(seeded.Id == id ? seeded : null);
        public Task<IReadOnlyList<ScheduleSlot>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetByIdsAsync(TenantId tenantId, IReadOnlyCollection<ScheduleSlotId> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountByTenantAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByDateRangeAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByTenantIdsAndDateRangeAsync(IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByInstructorIdsAsync(IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetByInstructorIdsAndDateRangeAsync(IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetAllBookingOpenByDateRangeAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetActiveByTenantAndDateRangeAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(ScheduleSlot slot, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class ThrowingStudioInstructorRepository : IStudioInstructorRepository
    {
        public Task<StudioInstructor?> FindAsync(StudioInstructorId id, TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructor>> GetByLinkedActorIdsAsync(IReadOnlyList<PlatformActorId> actorIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructor>> GetByIdsAsync(IReadOnlyList<StudioInstructorId> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(StudioInstructor instructor, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    // #2534 — GetEventDetailHandler now unconditionally resolves the slot's (required) hall, so this
    // double must answer FindAsync rather than throw; this test suite exercises booking/notification
    // behaviour, not hall resolution, so "hall row not found" (null) is a fine, uninteresting answer.
    // The remaining members stay throwing — the handler never calls them.
    private sealed class ThrowingHallRepository : IHallRepository
    {
        public Task<Hall?> FindAsync(HallId id, TenantId tenantId, CancellationToken ct) => Task.FromResult<Hall?>(null);
        public Task<IReadOnlyList<Hall>> GetByTenantAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(Hall hall, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task DeleteAsync(Hall hall, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class ThrowingWaitlistRepository : IWaitlistRepository
    {
        public Task<IReadOnlyList<WaitlistEntry>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<WaitlistEntry?> FindAsync(WaitlistEntryId id, TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<WaitlistEntry?> FindQueuedAsync(TenantId tenantId, BookingClientId clientId, BookingSlotId slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WaitlistEntry>> GetQueuedBySlotAsync(TenantId tenantId, BookingSlotId slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountQueuedForSlotAsync(TenantId tenantId, BookingSlotId slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> GetNextPositionAsync(TenantId tenantId, BookingSlotId slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(WaitlistEntry entry, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class ThrowingTenantRepository : ITenantRepository
    {
        public Task<Tenant?> FindAsync(TenantId id, CancellationToken ct) => throw new NotSupportedException();
        public Task<Tenant?> FindBySlugAsync(string slug, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(Tenant tenant, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeClientRepository : IClientRepository
    {
        public List<Client> Added { get; } = [];

        public Task<Client?> FindAsync(CrmClientId id, TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<Client?> FindByLinkedActorAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken ct) => Task.FromResult<Client?>(null);
        public Task<Client?> FindByEmailAsync(TenantId tenantId, string email, CancellationToken ct) => Task.FromResult<Client?>(null);
        public Task<IReadOnlyList<Client>> SearchAsync(TenantId tenantId, string? searchTerm, int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Client>> GetByIdsAsync(TenantId tenantId, IReadOnlyCollection<CrmClientId> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountAsync(TenantId tenantId, string? searchTerm, CancellationToken ct) => throw new NotSupportedException();

        public Task AddAsync(Client client, CancellationToken ct)
        {
            Added.Add(client);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeBookingRepository : IBookingRepository
    {
        public Task<IReadOnlyList<Booking>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<Booking>>([]);

        public List<Booking> Added { get; } = [];
        public int ConfirmedCountForSlot { get; set; }

        public Task<Booking?> FindAsync(BookingId id, TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Booking>> GetByClientAsync(TenantId tenantId, BookingClientId clientId, int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountByClientAsync(TenantId tenantId, BookingClientId clientId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Booking>> GetByClientAcrossTenantsAsync(BookingClientId clientId, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountConfirmedByClientAsync(TenantId tenantId, BookingClientId clientId, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> HasActiveBookingForSlotAsync(TenantId tenantId, BookingClientId clientId, BookingSlotId slotId, CancellationToken ct) => Task.FromResult(false);
        public Task<int> CountConfirmedForSlotAsync(TenantId tenantId, BookingSlotId slotId, CancellationToken ct) => Task.FromResult(ConfirmedCountForSlot);
        public Task<IReadOnlyList<Booking>> GetBySlotAsync(TenantId tenantId, BookingSlotId slotId, CancellationToken ct) => throw new NotSupportedException();

        public Task AddAsync(Booking booking, CancellationToken ct)
        {
            Added.Add(booking);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeNotificationRepository : INotificationRepository
    {
        public List<NotificationRequest> Added { get; } = [];

        public Task<NotificationRequest?> FindAsync(NotificationId id, TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<NotificationRequest>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => Task.FromResult<IReadOnlyList<NotificationRequest>>([]);

        public Task<IReadOnlyList<NotificationRequest>> GetPendingAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<NotificationRequest>> GetDueForDeliveryAsync(NotificationChannel channel, int maxRetryCount, int batchSize, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> GetUnreadCountAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> ExistsForCorrelationAsync(TenantId tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken ct) => Task.FromResult(false);
        public Task MarkAllReadAsync(TenantId tenantId, DateTimeOffset readAtUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<NotificationRequest>> GetByRecipientRefsAsync(TenantId tenantId, IReadOnlyCollection<string> recipientRefs, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> GetUnreadCountByRecipientRefsAsync(TenantId tenantId, IReadOnlyCollection<string> recipientRefs, CancellationToken ct) => throw new NotSupportedException();
        public Task MarkReadByRecipientRefsAsync(TenantId tenantId, IReadOnlyCollection<string> recipientRefs, DateTimeOffset readAtUtc, CancellationToken ct) => throw new NotSupportedException();

        public Task<bool> TryAddAsync(NotificationRequest notification, CancellationToken ct)
        {
            Added.Add(notification);
            return Task.FromResult(true);
        }

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class ThrowingNotificationRepository : INotificationRepository
    {
        public Task<NotificationRequest?> FindAsync(NotificationId id, TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<NotificationRequest>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => Task.FromResult<IReadOnlyList<NotificationRequest>>([]);

        public Task<IReadOnlyList<NotificationRequest>> GetPendingAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<NotificationRequest>> GetDueForDeliveryAsync(NotificationChannel channel, int maxRetryCount, int batchSize, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> GetUnreadCountAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> ExistsForCorrelationAsync(TenantId tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken ct) => throw new InvalidOperationException("Simulated Notifications module outage.");
        public Task MarkAllReadAsync(TenantId tenantId, DateTimeOffset readAtUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<NotificationRequest>> GetByRecipientRefsAsync(TenantId tenantId, IReadOnlyCollection<string> recipientRefs, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> GetUnreadCountByRecipientRefsAsync(TenantId tenantId, IReadOnlyCollection<string> recipientRefs, CancellationToken ct) => throw new NotSupportedException();
        public Task MarkReadByRecipientRefsAsync(TenantId tenantId, IReadOnlyCollection<string> recipientRefs, DateTimeOffset readAtUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> TryAddAsync(NotificationRequest notification, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeNotificationPreferenceRepository : INotificationPreferenceRepository
    {
        public Task<NotificationPreference?> FindAsync(TenantId tenantId, string recipientId, string notificationType, NotificationChannel channel, CancellationToken ct) => Task.FromResult<NotificationPreference?>(null);
        public Task<IReadOnlyList<NotificationPreference>> GetByRecipientAsync(TenantId tenantId, string recipientId, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(NotificationPreference preference, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }
}
