// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Application.Queries;

// The busy stretches of one local day of a hall, each clipped to that day and sorted by start (a class that crosses midnight is in both days, cut at the border).
public sealed record HallDayBusy(DateOnly Date, IReadOnlyList<HallBusyInterval> Intervals);
