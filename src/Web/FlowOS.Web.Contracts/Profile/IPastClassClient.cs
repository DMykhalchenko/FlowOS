// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Student;

namespace FlowOS.Web.Profile;

// #6364 — what a SEALED class looks like afterwards: how many came, and — to the person who taught it —
// who. The host roster (AttendanceAdminClient.GetRosterForSlotAsync) already names people, but it is the
// studio's working surface: tenant-scoped, write-adjacent (it settles ledger edges on read), and gated to
// the host, so a guest teacher who taught in someone else's studio had no way to see their own class.
//
// The name list is authorised by the viewer's OWN Present Teacher/Host part on this occurrence, not by
// tenant membership — the same cross-tenant, subject-keyed reading the profile's taught list already uses
// (#1753). Everyone else gets the count. The check is here, server-side; the page only renders what came back.
public interface IPastClassClient
{
    Task<PastClassDto?> GetAsync(Guid slotId, PlatformActorId viewer, CancellationToken cancellationToken);
}

// Attendees is null when the viewer may not see names — deliberately distinct from an empty list, which
// means «you taught it and nobody came».
public sealed record PastClassDto(int PresentCount, IReadOnlyList<PastClassAttendeeDto>? Attendees);

public sealed record PastClassAttendeeDto(Guid ActorId, string DisplayName, string? AvatarRef);
