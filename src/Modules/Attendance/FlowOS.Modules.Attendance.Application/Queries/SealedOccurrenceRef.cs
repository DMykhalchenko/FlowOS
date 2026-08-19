// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Attendance.Application.Queries;

// A read-projection of a sealed occurrence: the opaque Scheduling slot it references, the tenant it
// happened in, and when it was sealed. The event's display detail (title, discipline, instructor,
// hall) lives in Scheduling and is joined by SlotId at the Web composition root — Attendance keeps no
// such fields (it stores who was present, not what/when/where).
public sealed record SealedOccurrenceRef(Guid SlotId, Guid TenantId, DateTimeOffset SealedAt);
