using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Application;

internal sealed class FakeBookingRepository : IBookingRepository
{
    private readonly List<BookingAggregate> _store = [];

    public Task<string?> ConsumeReturnKeyAsync(string keyHash, DateTimeOffset nowUtc, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(b => b.ReturnKeyHash == keyHash)?.ConsumeReturnKey(nowUtc));

    public Task<BookingAggregate?> FindByPersonalLinkHashAsync(string tokenHash, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(b => b.PersonalLinkHash == tokenHash));

    public Task<BookingAggregate?> FindAsync(BookingId id, TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(b => b.Id == id && b.TenantId == tenantId));

    public Task<IReadOnlyList<BookingAggregate>> GetBySlotIdsAsync(IReadOnlyCollection<SlotId> slotIds, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<BookingAggregate>>(_store.Where(b => slotIds.Contains(b.SlotId)).ToList());


    public Task<IReadOnlyList<BookingAggregate>> GetByClientAsync(TenantId tenantId, ClientId clientId, int skip, int take, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<BookingAggregate>>(
            _store.Where(b => b.TenantId == tenantId && b.ClientId == clientId).Skip(skip).Take(take).ToList());

    public Task<int> CountByClientAsync(TenantId tenantId, ClientId clientId, CancellationToken cancellationToken)
        => Task.FromResult(_store.Count(b => b.TenantId == tenantId && b.ClientId == clientId));

    public Task<IReadOnlyList<SlotId>> GetConfirmedSlotIdsByClientAsync(TenantId tenantId, ClientId clientId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<SlotId>>(
            _store.Where(b => b.TenantId == tenantId && b.ClientId == clientId && b.Status == BookingStatus.Confirmed)
                  .Select(b => b.SlotId).Distinct().ToList());
    public Task<IReadOnlyList<FlowOS.Modules.Booking.Application.Queries.BookingAttributionRow>> GetAttributionRowsForSlotsAsync(IReadOnlyCollection<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId> slotIds, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FlowOS.Modules.Booking.Application.Queries.BookingAttributionRow>>([]);

    public Task<IReadOnlyList<FlowOS.Modules.Booking.Application.Queries.BookingAttributionRow>> GetAttributionRowsAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId? tenant, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct) => throw new NotSupportedException();

    public Task<IReadOnlyList<BookingAggregate>> GetByClientAcrossTenantsAsync(ClientId clientId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<BookingAggregate>>(_store.Where(b => b.ClientId == clientId).ToList());

    public Task<int> CountConfirmedByClientAsync(TenantId tenantId, ClientId clientId, CancellationToken cancellationToken)
        => Task.FromResult(_store.Count(b =>
            b.TenantId == tenantId && b.ClientId == clientId && b.Status == BookingStatus.Confirmed));

    public Task<bool> HasActiveBookingForSlotAsync(TenantId tenantId, ClientId clientId, SlotId slotId, CancellationToken cancellationToken)
        => Task.FromResult(_store.Any(b =>
            b.TenantIdOrNull == tenantId && b.Subject == BookingSubject.OfClient(clientId) && b.SlotId == slotId
            && b.Status != BookingStatus.Cancelled));

    public Task<bool> HasActiveBookingForSlotAsync(TenantId tenantId, BookingSubject subject, SlotId slotId, CancellationToken cancellationToken)
        => Task.FromResult(_store.Any(b =>
            b.TenantIdOrNull == tenantId && b.Subject == subject && b.SlotId == slotId
            && b.Status != BookingStatus.Cancelled));

    public Task<int> CountConfirmedForSlotAsync(TenantId tenantId, SlotId slotId, CancellationToken cancellationToken)
        => Task.FromResult(_store.Count(b =>
            b.TenantIdOrNull == tenantId && b.SlotId == slotId && b.Status == BookingStatus.Confirmed));

    public Task<bool> HasActiveBookingForSlotByActorAsync(PlatformActorId actorId, SlotId slotId, CancellationToken cancellationToken)
        => Task.FromResult(_store.Any(b =>
            b.Subject.Kind == BookingSubjectKind.PlatformActor && b.Subject.Id == actorId.Value
            && b.SlotId == slotId && b.Status != BookingStatus.Cancelled));

    public Task<IReadOnlyList<BookingAggregate>> FindAllByClientAsync(TenantId tenantId, ClientId clientId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<BookingAggregate>>(
            _store.Where(b => b.TenantId == tenantId && b.Subject.Kind == BookingSubjectKind.Client && b.Subject.Id == clientId.Value).ToList());

    public Task<bool> HasActiveBookingForSlotByClientAsync(TenantId tenantId, ClientId clientId, SlotId slotId, CancellationToken cancellationToken)
        => Task.FromResult(_store.Any(b =>
            b.TenantId == tenantId && b.Subject.Kind == BookingSubjectKind.Client && b.Subject.Id == clientId.Value
            && b.SlotId == slotId && b.Status != BookingStatus.Cancelled));

    public Task<IReadOnlyList<BookingAggregate>> FindByActorSubjectAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<BookingAggregate>>(
            _store.Where(b => b.Subject.Kind == BookingSubjectKind.PlatformActor && b.Subject.Id == actorId.Value)
                  .OrderBy(b => b.Id.Value).ToList());

    public Task<IReadOnlyDictionary<SlotId, int>> CountConfirmedForSlotsAsync(IReadOnlyCollection<SlotId> slotIds, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyDictionary<SlotId, int>>(
            _store.Where(b => slotIds.Contains(b.SlotId) && b.Status == BookingStatus.Confirmed)
                  .GroupBy(b => b.SlotId)
                  .ToDictionary(g => g.Key, g => g.Count()));

    public Task<IReadOnlyDictionary<SlotId, int>> CountConfirmedInPersonForSlotsAsync(IReadOnlyCollection<SlotId> slotIds, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyDictionary<SlotId, int>>(
            _store.Where(b => slotIds.Contains(b.SlotId) && b.Status == BookingStatus.Confirmed && b.AttendanceMode == AttendanceMode.InPerson)
                  .GroupBy(b => b.SlotId)
                  .ToDictionary(g => g.Key, g => g.Count()));

    public Task<IReadOnlyDictionary<ClientId, IReadOnlyList<SlotId>>> GetActiveSlotIdsByClientsAsync(TenantId tenantId, IReadOnlyCollection<ClientId> clientIds, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<IReadOnlyList<BookingAggregate>> GetBySlotAsync(TenantId tenantId, SlotId slotId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<BookingAggregate>>(
            _store.Where(b => b.TenantId == tenantId && b.SlotId == slotId).OrderBy(b => b.RequestedAtUtc).ThenBy(b => b.Id.Value).ToList());

    public Task<BookingAggregate?> FindInvitationAsync(BookingId id, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(b => b.Id == id && b.IsInvitation && !b.IsTransferProposal));

    public Task<IReadOnlyDictionary<SlotId, int>> CountHeldInvitationsForSlotsAsync(IReadOnlyCollection<SlotId> slotIds, DateTimeOffset nowUtc, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyDictionary<SlotId, int>>(
            _store.Where(b => slotIds.Contains(b.SlotId) && (b.IsOpenInvitation || b.IsOpenTransferProposal) && b.InviteExpiresAtUtc > nowUtc)
                  .GroupBy(b => b.SlotId)
                  .ToDictionary(g => g.Key, g => g.Count()));

    public Task<IReadOnlyList<BookingAggregate>> GetOpenInvitationsForStudentAsync(PlatformActorId studentActorId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<BookingAggregate>>(
            _store.Where(b => b.IsOpenInvitation && !b.IsTransferProposal && b.Subject.Id == studentActorId.Value && b.InviteExpiresAtUtc > nowUtc).ToList());

    public Task<IReadOnlyList<BookingAggregate>> GetOpenInvitationsByTeacherAsync(PlatformActorId teacherActorId, PlatformActorId studentActorId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<BookingAggregate>>(
            _store.Where(b => b.IsOpenInvitation && !b.IsTransferProposal && b.Subject.Id == studentActorId.Value && b.InvitedByActorId == teacherActorId.Value && b.InviteExpiresAtUtc > nowUtc).ToList());

    public Task<IReadOnlyList<BookingAggregate>> GetByIdsAsync(IReadOnlyCollection<BookingId> ids, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<BookingAggregate>>(_store.Where(b => ids.Contains(b.Id)).ToList());

    public Task<BookingAggregate?> FindTransferProposalAsync(BookingId id, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(b => b.Id == id && b.IsTransferProposal));

    public Task<BookingAggregate?> FindOpenTransferProposalForBookingAsync(BookingId fromBookingId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(b => b.TransferFromBookingId == fromBookingId.Value && b.Status == BookingStatus.Requested && b.InviteExpiresAtUtc > nowUtc));

    public Task<IReadOnlyList<BookingAggregate>> GetOpenTransferProposalsForBookingsAsync(IReadOnlyCollection<BookingId> fromBookingIds, DateTimeOffset nowUtc, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<BookingAggregate>>(
            _store.Where(b => b.TransferFromBookingId is { } f && fromBookingIds.Any(id => id.Value == f) && b.Status == BookingStatus.Requested && b.InviteExpiresAtUtc > nowUtc).ToList());

    public Task<IReadOnlyList<BookingAggregate>> GetDueInvitationsAsync(DateTimeOffset nowUtc, int take, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<BookingAggregate>>(
            _store.Where(b => (b.IsOpenInvitation || b.IsOpenTransferProposal) && b.InviteExpiresAtUtc <= nowUtc).Take(take).ToList());

    public Task AddAsync(BookingAggregate booking, CancellationToken cancellationToken)
    {
        _store.Add(booking);
        return Task.CompletedTask;
    }

    public int SaveCount { get; private set; }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.CompletedTask;
    }

    public Task<TResult> ExecuteUnderSlotCapacityLockAsync<TResult>(SlotId slotId, Func<CancellationToken, Task<TResult>> work, CancellationToken ct) => work(ct);
}
