// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// D52-B1 / #10300 — the clock's check of «Скасувати, якщо мало записів» for one class. The caller is the system, so there is no actor: the lookup is scoped to
// the tenant that owns the class (a null tenant names a class with no studio, an independent teacher's, and reaches only such a class), as an alarm's is.
public sealed record ApplyMinBookingsRuleCommand(TenantId? TenantId, ScheduleSlotId SlotId, DateTimeOffset NowUtc);

public enum MinBookingsCheckOutcome
{
    NotDue = 0,
    WentOn = 1,
    Cancelled = 2,
}

public sealed class ApplyMinBookingsRuleHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly ISlotBookedCountReader _booked;

    public ApplyMinBookingsRuleHandler(IScheduleSlotRepository repository, ISlotBookedCountReader booked)
    {
        _repository = repository;
        _booked = booked;
    }

    public async Task<MinBookingsCheckOutcome> HandleAsync(ApplyMinBookingsRuleCommand command, CancellationToken cancellationToken)
    {
        var slot = await SlotAlarmLookup.FindAsync(_repository, command.TenantId, command.SlotId, cancellationToken).ConfigureAwait(false);

        if (!slot.IsMinBookingsCheckDue(command.NowUtc))
            return MinBookingsCheckOutcome.NotDue;

        var booked = await _booked.CountAsync(slot.Id, cancellationToken).ConfigureAwait(false);
        var cancelled = slot.CompleteMinBookingsCheck(booked, command.NowUtc);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return cancelled ? MinBookingsCheckOutcome.Cancelled : MinBookingsCheckOutcome.WentOn;
    }
}
