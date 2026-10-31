// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Booking.Application.Commands;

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
internal sealed class WaitlistPromotionExpiryWorker : PeriodicWorker
{
    // Well under the two-hour window: a seat should not sit unoffered for a tenth of the time somebody had
    // to claim it. Cheap — one indexed query that returns nothing almost every time it runs.
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(5);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<WaitlistPromotionExpiryWorker> _logger;

    public WaitlistPromotionExpiryWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        ILogger<WaitlistPromotionExpiryWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    // A sweep that throws must not kill the worker — PeriodicWorker logs it, records a failed tick, and
    // the next tick is a full retry: the work is idempotent, an offer that is still live simply is not
    // expired yet.
    protected override async Task ExecuteTickAsync(CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var expire = sp.GetRequiredService<ExpireWaitlistPromotionsHandler>();
        var freed = await expire
            .HandleAsync(new ExpireWaitlistPromotionsCommand(DateTimeOffset.UtcNow), ct)
            .ConfigureAwait(false);

        if (freed.Count == 0)
            return;

        var offerer = sp.GetRequiredService<WaitlistSeatOfferer>();
        foreach (var seat in freed)
            await offerer.OfferOnwardAsync(seat, ct).ConfigureAwait(false);

        _logger.LogInformation(
            "Expired {Count} waitlist promotion(s); their seats were offered to the next person in each queue.",
            freed.Count);
    }
}
