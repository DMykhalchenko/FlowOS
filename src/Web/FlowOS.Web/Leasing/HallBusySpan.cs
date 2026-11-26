// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Application.Queries;

namespace FlowOS.Web.Leasing;

/// <summary>One stretch of a hall's day that is not free, on the studio's own wall clock (D47-P3, #10828 layer 3d-2). The ends are local <see cref="DateTime"/>s, not times of day, because a stretch that
/// runs to midnight ends at 00:00 of the next date and a <see cref="TimeOnly"/> cannot say that. <see cref="Title"/> is the studio's own class; null for a rented stretch.</summary>
public sealed record HallBusySpan(DateTime StartLocal, DateTime EndLocal, HallBusyKind Kind, string? Title);
