// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using AttendanceSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;

namespace FlowOS.Web.Attendance;

// #3142 — the clock-driven open sweep, factored OUT of the BackgroundService so it is directly testable
// (the service is a thin timer around it). Composed in Web because it spans Scheduling (candidate slots)
// + Identity (host actor) + Attendance (open command), and no module may reference another (#1904).
//
// SCOPE OF THIS SLICE: the sweep opens an occurrence with the Host part PENDING and the slot's real end
// time, so a class becomes a fact by the clock — the epic keystone. It deliberately does NOT pre-populate
// expected teacher/student parts: those are the still-in-design self-attestation part model (#3144,
// variant B, co-owned) and the instructor-actor resolution has its own trap (#2719); pre-laying them here
// would couple to an unsettled design. Participant pre-population lands with the closing-form work.
public sealed class ClassLifecycleSweeper
{
    private readonly IScheduleSlotRepository _slots;
    private readonly IStudioInstructorRepository _instructors;
    private readonly IActOccurrenceRepository _occurrences;
    private readonly ITenantHostResolver _hostResolver;
    private readonly OpenOccurrenceOnScheduleHandler _open;
    private readonly IReleaseFlagGate _flags;
    private readonly ClassLifecycleOptions _options;
    private readonly ILogger<ClassLifecycleSweeper> _logger;

    public ClassLifecycleSweeper(
        IScheduleSlotRepository slots,
        IStudioInstructorRepository instructors,
        IActOccurrenceRepository occurrences,
        ITenantHostResolver hostResolver,
        OpenOccurrenceOnScheduleHandler open,
        IReleaseFlagGate flags,
        IOptions<ClassLifecycleOptions> options,
        ILogger<ClassLifecycleSweeper> logger)
    {
        _slots = slots;
        _instructors = instructors;
        _occurrences = occurrences;
        _hostResolver = hostResolver;
        _open = open;
        _flags = flags;
        _options = options.Value;
        _logger = logger;
    }

    // Opens an occurrence for every published, non-cancelled class whose start passed within the lookback
    // window and has none yet. `now` is passed in, not read from the clock, so the horizon is testable.
    // Returns the count opened this sweep.
    public async Task<int> SweepAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        // The switch lives here (not only in the service) so it is authoritative and directly testable:
        // disabled → nothing is opened, whatever the timer does.
        if (!_options.AutoOpenEnabled)
            return 0;

        // GetAllBookingOpenByDateRange filters Status == BookingOpen, which excludes BOTH Draft (not yet
        // published) and Cancelled (did not happen) — exactly the population a class should auto-open for.
        // The window is [now - lookback, now]: a start that has already passed, but not long ago.
        var candidates = await _slots
            .GetAllBookingOpenByDateRangeAsync(now - _options.LookbackWindow, now, cancellationToken)
            .ConfigureAwait(false);

        var opened = 0;
        foreach (var slot in candidates)
        {
            var slotId = new AttendanceSlotId(slot.Id.Value);

            // DEC-364 — a slot with no venue tenant is an independent teacher's class (#4952): there is no studio, so
            // no Host account to resolve and no studio roster. The host part is the teacher themself (the slot's
            // practitioner owner), Pending until they confirm, and they conduct it. Its attendance is platform-scoped
            // and never written into a tenant CRM (INV-REL-002) — every consumer skips a null tenant (slice c).
            if (slot.TenantId is not { } slotTenantId)
            {
                // Dark until the flag is flipped (docs/process/feature-flags.md): before it, a venue-less slot is skipped exactly as it was (#4952).
                if (!_flags.IsEnabled(ReleaseFlags.AttendanceStudioLessOccurrence) || slot.Owner.Kind != SlotOwnerKind.Practitioner)
                    continue;

                var existingStudioLess = await _occurrences.FindBySlotAsync(slotId, null, cancellationToken).ConfigureAwait(false);
                if (existingStudioLess is not null)
                    continue;

                var teacher = TrustSubjectRef.From(new PlatformActorId(slot.Owner.Id));
                await _open.HandleAsync(
                    new OpenOccurrenceOnScheduleCommand(
                        null, slotId, teacher, slot.ScheduledRange.EndUtc, slot.Discipline, Conductor: teacher,
                        PracticedDisciplines: PartDisciplines(slot),
                        AlarmSinceUtc: slot.AlarmSinceUtc),
                    cancellationToken).ConfigureAwait(false);
                opened++;
                continue;
            }

            // Cheap pre-check so a slot a host already opened (or a prior sweep opened) costs no host
            // resolution. The command is idempotent regardless (belt and suspenders), but this avoids the
            // Identity read on the common already-open path.
            var existing = await _occurrences.FindBySlotAsync(slotId, slotTenantId, cancellationToken).ConfigureAwait(false);
            if (existing is not null)
                continue;

            var host = await _hostResolver.ResolveHostActorAsync(slotTenantId, cancellationToken).ConfigureAwait(false);
            if (host is null)
            {
                // Cannot anchor a class on nobody — skip rather than guess. Warning, not error: a studio
                // with no Host account is a data state to notice, not a crash.
                _logger.LogWarning(
                    "ClassLifecycle: slot {SlotId} (tenant {TenantId}) started but has no Host account to anchor an "
                    + "occurrence on; skipping auto-open.", slot.Id.Value, slotTenantId.Value);
                continue;
            }

            // DEC-147 (#6362) — the class's teacher at the start conducts it. This sweep runs once the start has
            // passed, so the teacher read now IS the teacher at the start. An instructor with no linked platform
            // account (DEC-032) names nobody, and the host conducts.
            var conductor = slot.InstructorId is { } instructorId
                ? (await _instructors.GetByIdsAsync([instructorId], cancellationToken).ConfigureAwait(false))
                    .FirstOrDefault()?.LinkedActorId
                : null;

            await _open.HandleAsync(
                new OpenOccurrenceOnScheduleCommand(
                    slotTenantId, slotId, TrustSubjectRef.From(host.Value), slot.ScheduledRange.EndUtc, slot.Discipline,
                    Conductor: conductor is { } c ? TrustSubjectRef.From(c) : null,
                    PracticedDisciplines: PartDisciplines(slot),
                    AlarmSinceUtc: slot.AlarmSinceUtc),
                cancellationToken).ConfigureAwait(false);
            opened++;
        }

        return opened;
    }

    // DEC-384 / #7345 — the practices of the class's parts as they stand at the moment the occurrence opens (the slot is read fresh here, so a later edit of it changes
    // nothing). A class of one practice sends null: nothing is stored for it and it credits exactly what it always did.
    private static IReadOnlyList<string>? PartDisciplines(FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlot slot)
        => slot.EffectiveParts.Count > 1 ? [.. slot.EffectiveParts.Select(p => p.Discipline)] : null;
}
