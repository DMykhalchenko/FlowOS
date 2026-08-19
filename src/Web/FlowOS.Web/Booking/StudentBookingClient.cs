// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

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
    private readonly IServiceScopeFactory _scopeFactory;

    // #3138 / ADR-0014 — was constructor-injecting four circuit-lifetime deps (a query handler + three
    // repositories), so every read ran on the circuit's shared DbContext. The feed loads this alongside
    // other components, and their overlapping async reads raced the same context — "A second operation was
    // started on this context instance" (#2453), which failed EnrichAsync and emptied the commitment feed
    // intermittently. Resolve per-operation from a fresh child scope instead, like StudioSettingsClient /
    // SlotAttendanceProjectionClient (#3110).
    public StudentBookingClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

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
        // One child scope for the whole operation — its reads run sequentially on ITS OWN DbContext, off the
        // circuit's, so nothing on screen can race them (ADR-0014). The same "one scope, sequential reads"
        // shape as CrmAdminClient.GetClientCardAsync.
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var clientRepo = sp.GetRequiredService<IClientRepository>();
        var bookingsHandler = sp.GetRequiredService<GetClientBookingsAcrossTenantsQueryHandler>();
        var tenants = sp.GetRequiredService<ITenantRepository>();
        var slots = sp.GetRequiredService<IScheduleSlotRepository>();

        // #2965 — resolve the actor to every CRM client they are (one per studio they belong to); a booking
        // is stored under that per-tenant CRM client id, never the actor id. No linked client ⇒ no bookings.
        var clients = await clientRepo.GetByLinkedActorAcrossTenantsAsync(actorId, cancellationToken).ConfigureAwait(false);
        if (clients.Count == 0)
            return [];

        var bookings = new List<TenantScopedBookingDto>();
        foreach (var client in clients)
        {
            var forClient = await bookingsHandler.HandleAsync(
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
                var tenant = await tenants.FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
                tenantName = tenant?.Name ?? string.Empty;
                tenantNames[b.TenantId] = tenantName;
            }

            var slot = await slots.FindAsync(new ScheduleSlotId(b.SlotId), tenantId, cancellationToken).ConfigureAwait(false);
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
