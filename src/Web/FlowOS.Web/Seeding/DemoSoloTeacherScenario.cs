// SPDX-License-Identifier: Apache-2.0
using Bogus;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// #6764 — a teacher with no studio at all (DEC-147): a platform account, a class with no venue, and a
// learning plan of their own (DEC-146 (item 5 is DEC-154's)), with two students enrolled in it by PERSON rather than by a
// studio's client record. The account that every "no studio" path — public page, student calendar,
// teacher-owned plan — had no seeded person to be walked with.
// Create-once for the people and the plan; the teacher's upcoming class is topped up on every boot, because a
// date relative to the seed instant ages out and an empty schedule reads as broken (see DemoHotelingScenario).
internal sealed class DemoSoloTeacherScenario : ISeedScenario
{
    public const string TeacherEmail = "solo.teacher@demo.flowos.ua";
    public const string ProgressStudentEmail = "solo.progress@demo.flowos.ua";
    public const string NewStudentEmail = "solo.new@demo.flowos.ua";

    public string Name => "demo-solo-teacher";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var existing = await services.GetRequiredService<UserManager<FlowOSUser>>().FindByEmailAsync(TeacherEmail).ConfigureAwait(false);
        if (existing is not null)
        {
            await TopUpUpcomingClassAsync(services, new PlatformActorId(existing.Id), cancellationToken).ConfigureAwait(false);
            return;
        }

        var faker = new Faker("uk") { Random = new Randomizer(20261004) };
        var teacher = await DemoPeople.CreatePractitionerAsync(
            services, TeacherEmail, faker.Name.FullName(), ["Yin", "Meditation"], hostTenantId: null,
            SeedImages.SoloTeacherAvatars[0], SeedImages.GallerySlice(8, 5), cancellationToken).ConfigureAwait(false);

        await CreateUpcomingClassAsync(services, teacher.ActorId, cancellationToken).ConfigureAwait(false);

        var owner = PlanOwner.Practitioner(teacher.ActorId);
        var plan = await DemoLearningPlans.CreatePublishedAsync(
            services, owner, "yin-evenings", "Yin-вечори: чотири тижні",
            ["Знайомство з Yin", "Глибокі розтяжки", "Тиша та дихання", "Домашня практика"], cancellationToken)
            .ConfigureAwait(false);

        var enrol = services.GetRequiredService<EnrolStudentHandler>();
        var markComplete = services.GetRequiredService<MarkStepCompleteHandler>();

        var progressActor = await DemoPeople.CreateStudentAsync(
            services, ProgressStudentEmail, faker.Name.FullName(), SeedImages.StudentAvatars[3], cancellationToken).ConfigureAwait(false);
        var progressEnrollment = await enrol
            .HandleAsync(new EnrolStudentCommand(owner, plan.Id, EnrollmentSubject.OfActor(progressActor)), cancellationToken)
            .ConfigureAwait(false);
        foreach (var step in plan.Steps.Take(2))
            await markComplete
                .HandleAsync(new MarkStepCompleteCommand(owner, new EnrollmentId(progressEnrollment.EnrollmentId), step), cancellationToken)
                .ConfigureAwait(false);

        var newActor = await DemoPeople.CreateStudentAsync(
            services, NewStudentEmail, faker.Name.FullName(), SeedImages.StudentAvatars[4], cancellationToken).ConfigureAwait(false);
        await enrol.HandleAsync(new EnrolStudentCommand(owner, plan.Id, EnrollmentSubject.OfActor(newActor)), cancellationToken)
            .ConfigureAwait(false);
    }

    // No tenant, no venue: the teacher is the only possible owner, so the actor is what names them.
    private static async Task CreateUpcomingClassAsync(
        IServiceProvider services, PlatformActorId teacher, CancellationToken cancellationToken)
    {
        var start = new DateTimeOffset(SeedClock.Now(services).UtcDateTime.Date, TimeSpan.Zero).AddDays(3).AddHours(18);
        await services.GetRequiredService<CreateScheduleSlotHandler>()
            .HandleAsync(new CreateScheduleSlotCommand(
                TenantId: null, "Yin та розслаблення", start, start.AddHours(1).AddMinutes(15), 10, "Yin",
                CreatedByActorId: teacher, Location: "Київ, парк «Шевченка»"), cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task TopUpUpcomingClassAsync(
        IServiceProvider services, PlatformActorId teacher, CancellationToken cancellationToken)
    {
        var now = SeedClock.Now(services);
        var upcoming = await services.GetRequiredService<IScheduleSlotRepository>()
            .GetOwnedOrLedInWindowAsync(teacher, [], now, now.AddDays(30), cancellationToken).ConfigureAwait(false);
        if (upcoming.Count == 0)
            await CreateUpcomingClassAsync(services, teacher, cancellationToken).ConfigureAwait(false);
    }
}
