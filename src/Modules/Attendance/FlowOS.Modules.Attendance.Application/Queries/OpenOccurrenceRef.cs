// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Attendance.Application.Queries;

// DEC-059 — a still-Open occurrence past the timeout grace window, for OccurrenceTimeoutService to feed
// into TimeoutSealActOccurrenceCommand. Just enough to identify + re-fetch the aggregate. TenantId is null
// for a studio-less occurrence (DEC-364).
public sealed record OpenOccurrenceRef(Guid OccurrenceId, Guid? TenantId);
