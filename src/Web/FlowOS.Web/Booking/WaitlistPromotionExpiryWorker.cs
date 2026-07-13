using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

// #2602 — THE THING THAT MOVES THE CLOCK.
//
// A promotion offered a seat and never ended. The person invited could simply not come back, and the seat
// stayed free and offered to nobody: the cancellation that freed it had already been answered (#2575's
// unique key), so no event would ever fire for it again. The next person in the queue waited for a seat that
// was physically empty and would never hear about it.
//
// The owner decided (2026-07-13): two hours, back into the queue, and **a background job** — explicitly not
// "lazily, when someone next looks at the slot". That distinction is the whole reason this class exists: a
// seat that only frees itself when somebody happens to open the slot is a seat that stays hidden precisely
// when nobody is looking, which is the same defect one layer down.
//
// It lives in Web because it composes two modules: Booking ends the offer, Scheduling knows the slot's
// capacity, and Web is the only place allowed to hold both (#1904, same reason as
// WaitlistPromotionOnCancellationHandler).
internal sealed class WaitlistPromotionExpiryWorker : BackgroundService
{
    // Well under the two-hour window: a seat should not sit unoffered for a tenth of the time somebody had
    // to claim it. Cheap — one indexed query that returns nothing almost every time it runs.
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<WaitlistPromotionExpiryWorker> _logger;

    public WaitlistPromotionExpiryWorker(IServiceScopeFactory scopeFactory, ILogger<WaitlistPromotionExpiryWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await SweepAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // A sweep that throws must not kill the worker: the next tick is a full retry, and the work
                // is idempotent — an offer that is still live simply is not expired yet.
                _logger.LogError(ex, "Waitlist promotion expiry sweep failed; retrying on the next tick.");
            }

            if (!await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
                return;
        }
    }

    private async Task SweepAsync(CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var expire = sp.GetRequiredService<ExpireWaitlistPromotionsHandler>();
        var freed = await expire
            .HandleAsync(new ExpireWaitlistPromotionsCommand(DateTimeOffset.UtcNow), ct)
            .ConfigureAwait(false);

        if (freed.Count == 0)
            return;

        var promote = sp.GetRequiredService<PromoteFromWaitlistHandler>();
        var availability = sp.GetRequiredService<GetClassAvailabilityQueryHandler>();
        var bookings = sp.GetRequiredService<IBookingRepository>();

        foreach (var seat in freed)
        {
            // Scheduling names the slot in its own language (ScheduleSlotId), Booking in its own (SlotId) —
            // the same guid, deliberately not the same type. That separation IS the module boundary.
            var slot = await availability
                .HandleAsync(
                    new GetClassAvailabilityQuery(seat.TenantId, new ScheduleSlotId(seat.SlotId.Value)),
                    id => bookings.CountConfirmedForSlotAsync(seat.TenantId, new SlotId(id), ct),
                    ct)
                .ConfigureAwait(false);

            // The slot is gone. The offer has still correctly lapsed — the person is back in the queue —
            // but there is no seat left to hand to anyone.
            if (slot is null)
                continue;

            await promote
                .HandleAsync(
                    new PromoteFromWaitlistCommand(
                        seat.TenantId, seat.SlotId, slot.Capacity, seat.CancelledBookingId,
                        ExcludeEntryId: seat.LapsedEntryId),
                    ct)
                .ConfigureAwait(false);
        }

        _logger.LogInformation(
            "Expired {Count} waitlist promotion(s); their seats were offered to the next person in each queue.",
            freed.Count);
    }
}
