// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Scheduling;

// D52-B1 / #10300 — «Скасувати, якщо мало записів». Opened by the clock, not by an event: the moment the rule names (N hours before the start) is a time, and nothing
// announces a time. WHICH classes are looked at lives here; WHAT is decided (the one check, the cancellation with its numbers) lives in the aggregate, and the booked,
// the waitlist, the teacher and the space are told by the consumers of the ordinary ClassCancelled.
//
// Dark behind Release.Scheduling.MinBookingsCancel until the screens that set the rule exist (layer 3 of #10300).
public sealed class MinBookingsCancelSweeper
{
    // The longest the rule can look ahead (24 h) — a class further out than this has no moment yet.
    internal static readonly TimeSpan Horizon = TimeSpan.FromHours(MaxHoursBefore) + TimeSpan.FromMinutes(1);

    private static int MaxHoursBefore => MinBookingsRule.AllowedHours.Max();

    private readonly IScheduleSlotRepository _slots;
    private readonly ApplyMinBookingsRuleHandler _apply;
    private readonly IReleaseFlagGate _flags;
    private readonly ILogger<MinBookingsCancelSweeper> _logger;

    public MinBookingsCancelSweeper(
        IScheduleSlotRepository slots, ApplyMinBookingsRuleHandler apply, IReleaseFlagGate flags, ILogger<MinBookingsCancelSweeper> logger)
    {
        _slots = slots;
        _apply = apply;
        _flags = flags;
        _logger = logger;
    }

    // Returns how many classes this sweep cancelled. `now` is passed in so the moment is testable.
    public async Task<int> SweepAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!_flags.IsEnabled(ReleaseFlags.SchedulingMinBookingsCancel))
            return 0;

        var candidates = await _slots.GetAllBookingOpenByDateRangeAsync(now, now + Horizon, cancellationToken).ConfigureAwait(false);

        var cancelled = 0;
        foreach (var slot in candidates.Where(slot => slot.IsMinBookingsCheckDue(now)))
        {
            // One class's failure must not starve the ones behind it: it stays due, and is tried again on the next sweep.
            try
            {
                if (await _apply.HandleAsync(new ApplyMinBookingsRuleCommand(slot.TenantId, slot.Id, now), cancellationToken).ConfigureAwait(false)
                    == MinBookingsCheckOutcome.Cancelled)
                    cancelled++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "MinBookings: class {SlotId} skipped this sweep.", slot.Id.Value);
            }
        }

        return cancelled;
    }
}
