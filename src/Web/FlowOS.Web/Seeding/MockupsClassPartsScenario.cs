// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using ActCommitKind = FlowOS.Modules.Attendance.Domain.ValueObjects.CommitKind;
using ActOccurrenceId = FlowOS.Modules.Attendance.Domain.ValueObjects.ActOccurrenceId;
using ActSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;
using ActSubject = FlowOS.Modules.Attendance.Domain.ValueObjects.TrustSubjectRef;

namespace FlowOS.Web.Seeding;

// DEC-229 item 3 / DEC-384 (#7345) — a class of several parts that already happened, conducted through the real path (create → open → record present → seal), so the whole
// consequence can be walked with a real database: the practices the occurrence remembers, one mastery credit per DISTINCT practice for every present person, and the leader
// windows. Parts have no screen to enter them from yet (the «Складники» step of the wizard, #7317), so this is their only door; it goes when that step lands.
//
// The class: Vinyasa 30 (the studio's first roster instructor) · Vinyasa 30 (the same person) · Meditation 30 (the second one, when the studio has one). «Vinyasa 30 + Vinyasa 30»
// is the owner's own example of ONE visit of a practice, so each person must end with exactly two credits — Vinyasa and Meditation — not three.
//
// Needs the studio of MockupsScenario and its people, so it does nothing until they exist. Idempotent: skips when the class exists. Selected only by FLOWOS_SEED_PROFILE=mockups;
// no stand that does not name that profile runs it, and seeding is off on production.
internal sealed class MockupsClassPartsScenario : ISeedScenario
{
    internal const string ClassTitle = "Віньяса і медитація: три частини";

    internal static readonly TimeSpan ClassLength = TimeSpan.FromMinutes(90);

    // The reflection window is 48 hours (ActOccurrence.ReflectionWindow); the search stays well inside it.
    private const int MaxStepsBack = 48;
    private static readonly TimeSpan Step = TimeSpan.FromMinutes(30);

    // The latest end at or before `latestEnd`, on the half-hour grid, whose window [end - length, end] overlaps none of `busy`.
    internal static DateTimeOffset LatestFreeEnd(DateTimeOffset latestEnd, TimeSpan length, IEnumerable<(DateTimeOffset StartUtc, DateTimeOffset EndUtc)> busy)
    {
        var taken = busy.ToList();
        for (var i = 0; i <= MaxStepsBack; i++)
        {
            var end = latestEnd - i * Step;
            var start = end - length;
            if (!taken.Any(t => t.StartUtc < end && t.EndUtc > start))
                return end;
        }

        throw new InvalidOperationException("seed.class_parts_no_free_window");
    }

    public string Name => "mockups-class-parts-v1";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenants = services.GetRequiredService<ITenantRepository>();
        var studio = await tenants.FindBySlugAsync(MockupsScenario.Slug, cancellationToken).ConfigureAwait(false);
        var users = services.GetRequiredService<UserManager<FlowOSUser>>();
        var host = await users.FindByEmailAsync(MockupsScenario.HostEmail).ConfigureAwait(false);
        var teacher = await users.FindByEmailAsync(MockupsScenario.TeacherEmail).ConfigureAwait(false);
        var firstStudent = await users.FindByEmailAsync(MockupsScenario.OtherStudentEmails[0]).ConfigureAwait(false);
        var secondStudent = await users.FindByEmailAsync(MockupsScenario.OtherStudentEmails[1]).ConfigureAwait(false);
        if (studio is null || host is null || teacher is null || firstStudent is null || secondStudent is null)
            return;

        var tenantId = studio.Id;
        var slots = services.GetRequiredService<IScheduleSlotRepository>();
        var existing = await slots.GetByTenantAsync(tenantId, 0, 1000, cancellationToken).ConfigureAwait(false);
        if (existing.Any(s => s.Title == ClassTitle))
            return;

        var watermark = await DemoPeople.OutboxWatermarkAsync(services, cancellationToken).ConfigureAwait(false);

        // The roster's first two people lead the parts; with a single one, the last part has no leader of its own (the leader of the class leads it).
        var roster = await services.GetRequiredService<IStudioInstructorRepository>()
            .GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
        StudioInstructorId? first = roster.Count > 0 ? roster[0].Id : null;
        StudioInstructorId? second = roster.Count > 1 ? roster[1].Id : null;

        // A class that already happened: ended an hour ago, so the act sits inside the reflection window like the other conducted classes of the seeds.
        // The handler checks no availability and the hall has an exclusion constraint, while MockupsScenario fills the halls on the clock of the week: at some hours
        // «an hour ago» lands on one of its classes. So the hall is named here (the one the handler would take) and the class moves back until its window is free.
        var halls = await services.GetRequiredService<IHallRepository>().GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var hall = halls.Count > 0 ? halls[0] : throw new InvalidOperationException("schedule.studio_has_no_space");
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        // The hall is not the only thing the class needs free: a leader is committed for the window of their part, and the table that guards it (ex_slot_leader_windows_no_overlap)
        // refuses a second class of the same person at that hour wherever it is held. So «busy» is whatever the repository itself counts as overlapping for the hall OR a leader.
        var searchFrom = now.AddHours(-1) - TimeSpan.FromMinutes(MaxStepsBack * Step.TotalMinutes) - ClassLength;
        var clashing = (await slots.GetOverlappingAsync(tenantId, searchFrom, now, hall.Id, first, null, cancellationToken).ConfigureAwait(false))
            .Concat(second is null
                ? []
                : await slots.GetOverlappingAsync(tenantId, searchFrom, now, null, second, null, cancellationToken).ConfigureAwait(false));
        var busy = clashing
            .Where(s => s.TimeRange is not null)
            .Select(s => (s.TimeRange!.Value.StartUtc, s.TimeRange!.Value.EndUtc));
        var end = LatestFreeEnd(now.AddHours(-1), ClassLength, busy);
        var slot = await services.GetRequiredService<CreateHistoricalScheduleSlotHandler>()
            .HandleAsync(new CreateHistoricalScheduleSlotCommand(
                tenantId, ClassTitle, end - ClassLength, end, 8, "Vinyasa", HallId: hall.Id, InstructorId: first,
                Parts:
                [
                    new SlotPartInput("Vinyasa", first, 30),
                    new SlotPartInput("Vinyasa", first, 30),
                    new SlotPartInput("Meditation", second, 30),
                ]), cancellationToken)
            .ConfigureAwait(false);

        var hostSubject = ActSubject.From(new PlatformActorId(host.Id));
        var teacherSubject = ActSubject.From(new PlatformActorId(teacher.Id));
        var studentSubjects = new[] { firstStudent, secondStudent }.Select(u => ActSubject.From(new PlatformActorId(u.Id))).ToList();

        // What the sweeper and the host's screen do when they open it: the distinct practices of the parts, part 0's first.
        var practices = slot.Parts!.Select(p => p.Discipline).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var opened = await services.GetRequiredService<OpenActOccurrenceHandler>()
            .HandleAsync(
                new OpenActOccurrenceCommand(
                    tenantId, new ActSlotId(slot.Id), hostSubject, slot.EndUtc, "Vinyasa", teacherSubject, studentSubjects,
                    PracticedDisciplines: practices.Count > 1 ? practices : null),
                cancellationToken)
            .ConfigureAwait(false);

        var occurrenceId = new ActOccurrenceId(opened.OccurrenceId);
        await services.GetRequiredService<RecordTeacherPresentHandler>()
            .HandleAsync(new RecordTeacherPresentCommand(tenantId, occurrenceId, teacherSubject, hostSubject), cancellationToken)
            .ConfigureAwait(false);

        var recordStudent = services.GetRequiredService<RecordStudentPresentHandler>();
        foreach (var student in studentSubjects)
            await recordStudent
                .HandleAsync(new RecordStudentPresentCommand(tenantId, occurrenceId, student, hostSubject, ActCommitKind.Booked), cancellationToken)
                .ConfigureAwait(false);

        await services.GetRequiredService<SealActOccurrenceHandler>()
            .HandleAsync(new SealActOccurrenceCommand(tenantId, occurrenceId, hostSubject), cancellationToken)
            .ConfigureAwait(false);

        // The mastery credits and the teacher-client edges are made by outbox consumers of the seal.
        await DemoPeople.DrainOutboxAsync(services, watermark, cancellationToken).ConfigureAwait(false);
    }
}
