// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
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

// Per-operation scope (ADR-0014): EventDetail renders inside the feed's master-detail, beside components
// with their own reads on the same circuit.
public sealed class PastClassClient : IPastClassClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PastClassClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<PastClassDto?> GetAsync(Guid slotId, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        if (detail is null)
            return null;

        // #12719 — a class with no studio has an occurrence only behind Release.Attendance.StudioLessOccurrence (the sweeper opens it), so no occurrence means nothing to show;
        // its occurrence carries no tenant and is looked up by a null one.
        TenantId? tenant = detail.TenantId is { } tenantGuid ? new TenantId(tenantGuid) : null;
        var occurrenceId = await sp.GetRequiredService<FindOccurrenceBySlotQueryHandler>()
            .HandleAsync(new FindOccurrenceBySlotQuery(tenant, new SlotId(slotId)), cancellationToken).ConfigureAwait(false);
        if (occurrenceId is null)
            return null;

        var occurrence = await sp.GetRequiredService<GetActOccurrenceQueryHandler>()
            .HandleAsync(new GetActOccurrenceQuery(tenant, new ActOccurrenceId(occurrenceId.Value)), cancellationToken).ConfigureAwait(false);
        if (occurrence is not { Status: OccurrenceStatus.Sealed })
            return null;

        var present = occurrence.Parts
            .Where(p => p.Role == ActRole.Student && p.Fulfilment == PartFulfilment.Present && p.Subject.HasValue)
            .Select(p => p.Subject!.Value)
            .Distinct()
            .ToList();

        if (!CanSeeNames(occurrence, viewer))
            return new PastClassDto(present.Count, null);

        var students = sp.GetRequiredService<IStudentClient>();
        var faces = await sp.GetRequiredService<IPersonAvatarClient>()
            .GetManyAsync([.. present.Select(id => new PlatformActorId(id))], cancellationToken).ConfigureAwait(false);

        // The person's OWN name (their StudentProfile), never the studio's CRM record of them: a guest teacher
        // is not the studio, and a client row is not a person (ADR-0016).
        var attendees = new List<PastClassAttendeeDto>(present.Count);
        foreach (var actorId in present)
        {
            var profile = await students.GetOwnProfileAsync(new PlatformActorId(actorId), cancellationToken).ConfigureAwait(false);
            attendees.Add(new PastClassAttendeeDto(actorId, profile?.DisplayName ?? string.Empty, faces.GetValueOrDefault(actorId)));
        }

        return new PastClassDto(present.Count, [.. attendees.OrderBy(a => a.DisplayName, StringComparer.CurrentCultureIgnoreCase)]);
    }

    internal static bool CanSeeNames(ActOccurrenceDto occurrence, PlatformActorId viewer) =>
        occurrence.Parts.Any(p => p.Subject == viewer.Value
            && p.Fulfilment == PartFulfilment.Present
            && p.Role is ActRole.Teacher or ActRole.Host);
}
