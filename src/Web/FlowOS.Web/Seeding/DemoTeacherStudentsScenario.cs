// SPDX-License-Identifier: Apache-2.0
using Bogus;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// #6764 — what a student sends a teacher and what a teacher sends a student, in every state either can be
// seen in. The teacher is the studio-less one from DemoSoloTeacherScenario: an inbox needs a person who
// has no studio to read it through.
//   · session-interest requests (#6232) — open, acknowledged, declined, withdrawn, in both formats
//     (individual and group, #6768) and each from its own
//     student, because the open-request limit is per student and practitioner and a single student cannot
//     hold all four;
//   · teacher → student invitations by contact (#6652) — pending, accepted (which draws the edge) and
//     revoked.
// Depends on demo-solo-teacher having run: when its teacher is absent this THROWS seed.solo_teacher_missing
// (SeedRunner logs it and carries on, the scenario not being fail-fast), rather than inventing a second
// teacher whose only purpose is to be written to. The windows of the requests are relative to the seed
// instant and age out like any seeded date; the request-expiry job moves the open one to Expired in time,
// which is a state worth seeing too.
// Idempotent: skips entirely if the first request-sending student already exists.
internal sealed class DemoTeacherStudentsScenario : ISeedScenario
{
    public const string OpenStudentEmail = "interest.open@demo.flowos.ua";
    public const string AcknowledgedStudentEmail = "interest.acknowledged@demo.flowos.ua";
    public const string DeclinedStudentEmail = "interest.declined@demo.flowos.ua";
    public const string WithdrawnStudentEmail = "interest.withdrawn@demo.flowos.ua";
    public const string InvitedStudentEmail = "invite.accepted@demo.flowos.ua";
    public const string PendingInviteContact = "invite.pending@demo.flowos.ua";
    public const string RevokedInviteContact = "invite.revoked@demo.flowos.ua";

    public string Name => "demo-teacher-students";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();
        if (await userManager.FindByEmailAsync(OpenStudentEmail).ConfigureAwait(false) is not null)
            return;

        var teacher = await userManager.FindByEmailAsync(DemoSoloTeacherScenario.TeacherEmail).ConfigureAwait(false);
        if (teacher is null)
            throw new InvalidOperationException("seed.solo_teacher_missing");
        var teacherId = new PlatformActorId(teacher.Id);

        var faker = new Faker("uk") { Random = new Randomizer(20261005) };
        var window = new DateTimeOffset(SeedClock.Now(services).UtcDateTime.Date, TimeSpan.Zero).AddDays(5).AddHours(17);

        var request = services.GetRequiredService<RequestSessionInterestHandler>();
        async Task<(PlatformActorId Student, SessionInterestRequestId Request)> SendAsync(string email, SessionFormat format, string note)
        {
            var student = await DemoPeople.CreateStudentAsync(services, email, faker.Name.FullName(), avatarFile: null, cancellationToken)
                .ConfigureAwait(false);
            var id = await request
                .HandleAsync(new RequestSessionInterestCommand(student, teacherId, window, SeekWhen.At(window, services.GetRequiredService<StudioTime>().Zone), format, note, StudioHint: null), cancellationToken)
                .ConfigureAwait(false);
            return (student, id);
        }

        await SendAsync(OpenStudentEmail, SessionFormat.Individual, "Чи можна додати вечірню групу? Зручно після шостої.").ConfigureAwait(false);

        var acknowledged = await SendAsync(AcknowledgedStudentEmail, SessionFormat.Group, "Хочу спробувати Yin вперше.").ConfigureAwait(false);
        await services.GetRequiredService<AcknowledgeSessionInterestHandler>()
            .HandleAsync(new AcknowledgeSessionInterestCommand(teacherId, acknowledged.Request), cancellationToken)
            .ConfigureAwait(false);

        var declined = await SendAsync(DeclinedStudentEmail, SessionFormat.Individual, "Можливо, у суботу вранці?").ConfigureAwait(false);
        await services.GetRequiredService<DeclineSessionInterestHandler>()
            .HandleAsync(new DeclineSessionInterestCommand(teacherId, declined.Request), cancellationToken)
            .ConfigureAwait(false);

        var withdrawn = await SendAsync(WithdrawnStudentEmail, SessionFormat.Group, "Передумав(ла), дякую.").ConfigureAwait(false);
        await services.GetRequiredService<WithdrawSessionInterestHandler>()
            .HandleAsync(new WithdrawSessionInterestCommand(withdrawn.Student, withdrawn.Request), cancellationToken)
            .ConfigureAwait(false);

        var invite = services.GetRequiredService<InviteStudentAsTeacherHandler>();
        var invitations = services.GetRequiredService<ITeacherStudentInvitationRepository>();

        await invite.HandleAsync(new InviteStudentAsTeacherCommand(teacherId, faker.Name.FullName(), PendingInviteContact), cancellationToken)
            .ConfigureAwait(false);

        var revokedToken = await invite
            .HandleAsync(new InviteStudentAsTeacherCommand(teacherId, faker.Name.FullName(), RevokedInviteContact), cancellationToken)
            .ConfigureAwait(false);
        var revoked = await invitations.FindByTokenAsync(revokedToken, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("seed.invitation_not_found");
        await services.GetRequiredService<RevokeTeacherStudentInvitationHandler>()
            .HandleAsync(new RevokeTeacherStudentInvitationCommand(teacherId, revoked.Id), cancellationToken)
            .ConfigureAwait(false);

        var acceptedToken = await invite
            .HandleAsync(new InviteStudentAsTeacherCommand(teacherId, faker.Name.FullName(), InvitedStudentEmail), cancellationToken)
            .ConfigureAwait(false);
        var invited = await DemoPeople.CreateStudentAsync(services, InvitedStudentEmail, faker.Name.FullName(), avatarFile: null, cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<AcceptTeacherStudentInvitationHandler>()
            .HandleAsync(new AcceptTeacherStudentInvitationCommand(acceptedToken, invited), cancellationToken)
            .ConfigureAwait(false);
    }
}
