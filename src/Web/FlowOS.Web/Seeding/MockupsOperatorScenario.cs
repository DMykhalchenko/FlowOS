// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Conversion;
using FlowOS.Modules.Platform.Application.Feedback;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Conversion;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// #8398 — what the board verification (#8226) could not compare for want of data: the operator queues
// (conversion leads, feedback, privacy requests) and a class with no studio, the only kind
// /practitioner/events/{SlotId}/edit opens. A second scenario beside MockupsScenario rather than an extension of
// it: that one returns as soon as its studio exists, so a database seeded before this one would never get these rows.
//
// Needs mock.teacher and mock.s1/s2 (MockupsScenario), so it does nothing until they exist.
// Idempotent: skips when its first lead exists.
internal sealed class MockupsOperatorScenario : ISeedScenario
{
    internal const string FirstLeadEmail = "mock.lead1@mockups.flowos.ua";
    internal const string VenuelessClassTitle = "Хатха в парку: без студії";

    public string Name => "mockups-operator-v31";

    private static readonly (string Name, string Email, string City, string Discipline)[] Leads =
    [
        ("Студія «Кора»", FirstLeadEmail, "Ужгород", "Hatha"),
        ("Йога-клуб Поділ", "mock.lead2@mockups.flowos.ua", "Київ", "Yin"),
        ("Зал «Рівновага»", "mock.lead3@mockups.flowos.ua", "Львів", "Pilates"),
        ("Простір «Ліс»", "mock.lead4@mockups.flowos.ua", "Одеса", "Vinyasa"),
    ];

    private static readonly (string Name, string Email, string Message)[] Feedback =
    [
        ("Ірина М.", "mock.s1@mockups.flowos.ua", "Гроші списалися, а запису немає. Оплата заняття, monobank."),
        ("Олег П.", "mock.s2@mockups.flowos.ua", "Фото не мого викладача на сторінці заняття."),
        ("Ірина С.", "mock.s3@mockups.flowos.ua", "Було б добре копіювати розклад на наступний тиждень."),
    ];

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var users = services.GetRequiredService<UserManager<FlowOSUser>>();
        var teacher = await users.FindByEmailAsync(MockupsScenario.TeacherEmail).ConfigureAwait(false);
        var firstStudent = await users.FindByEmailAsync(MockupsScenario.OtherStudentEmails[0]).ConfigureAwait(false);
        var secondStudent = await users.FindByEmailAsync(MockupsScenario.OtherStudentEmails[1]).ConfigureAwait(false);
        if (teacher is null || firstStudent is null || secondStudent is null)
            return;

        var leads = services.GetRequiredService<IConversionLeadRepository>();
        if (Email.TryCreate(FirstLeadEmail, out var firstLead)
            && await leads.FindByEmailAndCityAsync(firstLead, Leads[0].City, cancellationToken).ConfigureAwait(false) is not null)
            return;

        // The e-mail form is gone (layer 6i), but leads captured through it live on in the operator's queue, so the
        // queue's boards are seeded with the aggregate itself.
        var submittedAt = TimeProvider.System.GetUtcNow();
        foreach (var (name, email, city, discipline) in Leads)
            await leads.AddAsync(ConversionLead.Capture(name, email, city, discipline, null, submittedAt), cancellationToken).ConfigureAwait(false);
        await leads.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var submitFeedback = services.GetRequiredService<SubmitFeedbackHandler>();
        foreach (var (name, email, message) in Feedback)
            await submitFeedback.HandleAsync(new SubmitFeedbackCommand(name, email, message, Attribution: null), cancellationToken).ConfigureAwait(false);

        await services.GetRequiredService<RequestAccountDeletionHandler>()
            .HandleAsync(new RequestAccountDeletionCommand(new PlatformActorId(firstStudent.Id)), cancellationToken).ConfigureAwait(false);
        await services.GetRequiredService<RequestDataExportHandler>()
            .HandleAsync(new RequestDataExportCommand(new PlatformActorId(secondStudent.Id)), cancellationToken).ConfigureAwait(false);

        // Ahead of «now» on every weekday, like MockupsScenario's queue class.
        var studioTime = services.GetRequiredService<StudioTime>();
        var start = studioTime.StartOfDay(studioTime.Today.AddDays(3)).AddHours(18);
        await services.GetRequiredService<CreateScheduleSlotHandler>()
            .HandleAsync(new CreateScheduleSlotCommand(
                TenantId: null, VenuelessClassTitle, start, start.AddMinutes(60), Capacity: 10, "Hatha",
                PriceKopecks: 25000, Description: "Заняття ведучої без студії — його редагує /practitioner/events/{id}/edit.",
                CreatedByActorId: new PlatformActorId(teacher.Id), Location: "Київ, парк «Шевченка»"), cancellationToken).ConfigureAwait(false);
    }
}
