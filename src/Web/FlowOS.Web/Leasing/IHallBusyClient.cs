// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Web.Leasing;

/// <summary>What a time picker needs to strike out the busy chips of one hall on one day: the stretches that are not free, to the minute, on the studio's clock (#10828 layer 3d-2).</summary>
public interface IHallBusyClient
{
    /// <summary>The busy stretches of <paramref name="hallId"/> on the local <paramref name="date"/> of the studio, sorted by start. A hall of another studio and an unknown hall are the same refusal
    /// (<c>schedule.hall_not_found</c>). <paramref name="excludeSlotId"/> is the class being edited: its own stretch is not busy for itself.</summary>
    Task<IReadOnlyList<HallBusySpan>> ForDayAsync(TenantId tenant, Guid hallId, DateOnly date, Guid? excludeSlotId, CancellationToken cancellationToken);

    /// <summary>Where the evening begins for the time picker (D52-X42): the host's «Вечір з» (D18-EV) of the hall, in minutes from local midnight; null when the host has none (the picker then says 17:00).</summary>
    Task<int?> EveningFromMinutesAsync(TenantId tenant, Guid hallId, CancellationToken cancellationToken);
}
