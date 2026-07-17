using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

public sealed record EnrichedBookingDto(
    Guid BookingId,
    Guid TenantId,
    string TenantName,
    Guid SlotId,
    string SlotTitle,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string Status,
    DateTimeOffset? ConfirmedAtUtc,
    DateTimeOffset? CancelledAtUtc,
    string? CancellationReasonCode);

public interface IStudentBookingClient
{
    // Cross-tenant by design (#2017) — a student's bookings span studios (mirrors the
    // student feed, DEC-031/033). Keyed by the student's ACTOR: #2965 — a booking is stored under the
    // per-tenant CRM client id (ResolveOrCreateLinkedClient), NOT the actor id, so this resolves the
    // actor to every CRM client they are (one per studio) and unions their bookings. Querying by the raw
    // actor id — the old contract — matched nothing, so a student's own booking was invisible in «Актуальне».
    Task<IReadOnlyList<EnrichedBookingDto>> GetUpcomingBookingsAsync(
        PlatformActorId actorId, CancellationToken cancellationToken);

    Task<IReadOnlyList<EnrichedBookingDto>> GetBookingHistoryAsync(
        PlatformActorId actorId, CancellationToken cancellationToken);
}

public sealed class StudentBookingClient : IStudentBookingClient
{
    private readonly GetClientBookingsAcrossTenantsQueryHandler _bookings;
    private readonly IClientRepository _clients;
    private readonly IScheduleSlotRepository _slots;
    private readonly ITenantRepository _tenants;

    public StudentBookingClient(
        GetClientBookingsAcrossTenantsQueryHandler bookings,
        IClientRepository clients,
        IScheduleSlotRepository slots,
        ITenantRepository tenants)
    {
        _bookings = bookings;
        _clients = clients;
        _slots = slots;
        _tenants = tenants;
    }

    public async Task<IReadOnlyList<EnrichedBookingDto>> GetUpcomingBookingsAsync(
        PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var enriched = await EnrichAsync(actorId, cancellationToken).ConfigureAwait(false);
        return enriched.Where(b => b.Status == "Confirmed" && b.StartUtc >= now)
            .OrderBy(b => b.StartUtc)
            .ToList();
    }

    public async Task<IReadOnlyList<EnrichedBookingDto>> GetBookingHistoryAsync(
        PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var enriched = await EnrichAsync(actorId, cancellationToken).ConfigureAwait(false);
        return enriched.Where(b => b.Status == "Cancelled" || b.StartUtc < now)
            .OrderByDescending(b => b.StartUtc)
            .ToList();
    }

    private async Task<List<EnrichedBookingDto>> EnrichAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        // #2965 — resolve the actor to every CRM client they are (one per studio they belong to); a booking
        // is stored under that per-tenant CRM client id, never the actor id. No linked client ⇒ no bookings.
        var clients = await _clients.GetByLinkedActorAcrossTenantsAsync(actorId, cancellationToken).ConfigureAwait(false);
        if (clients.Count == 0)
            return [];

        var bookings = new List<TenantScopedBookingDto>();
        foreach (var client in clients)
        {
            var forClient = await _bookings.HandleAsync(
                new GetClientBookingsAcrossTenantsQuery(new ClientId(client.Id.Value)), cancellationToken).ConfigureAwait(false);
            bookings.AddRange(forClient);
        }

        // A booking belongs to exactly one client, so the union has no real duplicates; DistinctBy is a
        // cheap guard, not a dedupe need.
        var deduped = bookings.DistinctBy(b => b.Id).ToList();

        var tenantNames = new Dictionary<Guid, string>();
        var result = new List<EnrichedBookingDto>(deduped.Count);
        foreach (var b in deduped)
        {
            var tenantId = new TenantId(b.TenantId);
            if (!tenantNames.TryGetValue(b.TenantId, out var tenantName))
            {
                var tenant = await _tenants.FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
                tenantName = tenant?.Name ?? string.Empty;
                tenantNames[b.TenantId] = tenantName;
            }

            var slot = await _slots.FindAsync(new ScheduleSlotId(b.SlotId), tenantId, cancellationToken).ConfigureAwait(false);
            result.Add(new EnrichedBookingDto(
                b.Id,
                b.TenantId,
                tenantName,
                b.SlotId,
                slot?.Title ?? "Class",
                slot?.TimeRange.StartUtc ?? DateTimeOffset.MinValue,
                slot?.TimeRange.EndUtc ?? DateTimeOffset.MinValue,
                b.Status,
                b.ConfirmedAtUtc,
                b.CancelledAtUtc,
                b.CancellationReasonCode));
        }
        return result;
    }
}
