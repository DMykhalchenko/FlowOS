// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.DeveloperPlatform.Application.Accounts;
using FlowOS.Modules.DeveloperPlatform.Application.Apps;
using FlowOS.Modules.DeveloperPlatform.Application.Installations;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Relationships;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// D52-H3 (#9893) — the data the help centre's capture run needs on the demo seed, so that every step of the hall articles has something to photograph.
//
// The first capture run on this seed reported steps it could not take: «Як орендувати свій зал» needs the studio's rules row (the «Правила оренди» line exists only
// once a studio has one — a studio made by the wizard has it, the demo studios never did), and «Як знайти зал на годину» needs a hall someone ELSE offers for rent
// near the searcher's point. Neither is a defect of the product, both are a gap of the fixture — so it is closed here and not worked around in the test.
//
// Two studios, both existing demo fixtures (this scenario adds nothing of its own and skips whatever it does not find):
//   demo-s7     — the host the capture logs in as: gets the studio's RULES (no hall for rent: the studio's row never makes a hall rentable, DEC-381).
//   demo-collab — in Kyiv (50.4501, 30.5234): offers its hall for rent, so a search around «Київ» finds it. The searcher is not its member.
//
// The hall is open round the clock on purpose: the capture run searches «from now», and a hall with office hours shows nothing at night, so the pictures would depend on when the run happens.
//
// «Попит» and «Шукаємо викладача» (#10626): three students of demo-s7 (the smallest group a space or a teacher is shown, DEC-270) who declare Pilates and ask «усіх викладачів» for Meditation in Kyiv; the demo-s7 host lives in
// Kyiv and teaches it, so «Попит поруч» has a group, and «Попит» has a direction nobody in the studio leads. The studio looks for a Qigong teacher (the «Ведучі» block), and demo-collab looks for a Meditation teacher,
// which is what the demo-s7 host can answer.
//
// A reset of the overlay archives nothing of this: the students, the studios and what they published stay, and a reset of host-first-day makes a new demo-s7 host and studio. So a student is made once (with the interest
// and the «Шукаю» request), and the rest is repeated on every run: the host's city, the students' link to the studio that stands now, and a request only where the studio has none open for that direction.
//
// Create-once per studio by the presence of any terms row: a host who edited the rules is never overwritten on the next boot.
internal sealed class DemoHelpArticlesScenario : ISeedScenario
{
    private const string RulesStudioSlug = "demo-s7";
    private const string OfferingStudioSlug = "demo-collab";

    private const long HourPriceKopecks = 40000;
    private const long EveningPriceKopecks = 60000;
    private const int FreeCancelHours = 24;

    private const string StudentPassword = "Demo!Help#2026";
    private const string DemandCity = "Київ";
    private const string SoughtBySpaceOfTheCapture = "Qigong";
    private const string SoughtByTheOtherSpace = "Meditation";
    private const string UnledDiscipline = "Pilates";
    private const string StudioAppName = "Розклад на сайті";
    private const string StudioAppDeveloper = "Студія Код";

    private static readonly string[] DemandStudents =
        ["help.seek1@demo.flowos.ua", "help.seek2@demo.flowos.ua", "help.seek3@demo.flowos.ua"];

    public string Name => "demo-help-articles";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        await SeedDemandAsync(services, cancellationToken).ConfigureAwait(false);
        await SeedHallsAsync(services, cancellationToken).ConfigureAwait(false);
        await SeedStudioAppAsync(services, cancellationToken).ConfigureAwait(false);

        // The row «Переглянути» of a teacher comes from a sweep every few minutes, and a capture starts right after the reset: without this the step was photographed only when a tick happened to fall in between.
        await services.GetRequiredService<TeacherSeekSweep>().RunAsync(cancellationToken).ConfigureAwait(false);
    }

    // «Застосунки простору» (#10626) walks an app the studio allowed: a private app of the demo-s7 host, installed in their own studio (the one install a private app can have). A reset makes a new host and studio, so both are made
    // again; a studio that has any app is left alone.
    private static async Task SeedStudioAppAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var installations = services.GetRequiredService<ITenantAppInstallationRepository>();
        if (await services.GetRequiredService<ITenantRepository>().FindBySlugAsync(RulesStudioSlug, cancellationToken).ConfigureAwait(false) is not { } studio
            || await services.GetRequiredService<UserManager<FlowOSUser>>().FindByEmailAsync(DemoHostActivationScenario.HostEmail).ConfigureAwait(false) is not { } host
            || (await installations.GetLiveOfTenantAsync(studio.Id, cancellationToken).ConfigureAwait(false)).Count > 0)
            return;

        var actor = new PlatformActorId(host.Id);
        AppScope[] scopes = [AppScope.SchedulingRead, AppScope.BookingRead];
        var developerId = await services.GetRequiredService<RegisterDeveloperHandler>()
            .HandleAsync(actor, StudioAppDeveloper, cancellationToken).ConfigureAwait(false);
        var appId = await services.GetRequiredService<RegisterAppHandler>()
            .HandleAsync(actor, StudioAppName, cancellationToken).ConfigureAwait(false);
        var version = await services.GetRequiredService<AddAppVersionHandler>()
            .HandleAsync(actor, appId, scopes, cancellationToken).ConfigureAwait(false);

        // The product installs from the app's own sign-in page (AllowConsentHandler), which needs an app to come from; the row is the same.
        var app = await services.GetRequiredService<IAppRegistrationRepository>().FindAsync(appId, cancellationToken).ConfigureAwait(false);
        var developer = await services.GetRequiredService<IDeveloperAccountRepository>().FindAsync(developerId, cancellationToken).ConfigureAwait(false);
        installations.Add(TenantAppInstallation.Install(
            studio.Id, app!, developer!, developerManagesStudio: true, version, scopes, actor, SeedClock.Now(services)));
        await installations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task SeedDemandAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenants = services.GetRequiredService<ITenantRepository>();
        var users = services.GetRequiredService<UserManager<FlowOSUser>>();
        if (await tenants.FindBySlugAsync(RulesStudioSlug, cancellationToken).ConfigureAwait(false) is not { } studio
            || await users.FindByEmailAsync(DemoHostActivationScenario.HostEmail).ConfigureAwait(false) is not { } host)
            return;

        var evenings = new SeekWhen(SeekDays.Tuesday | SeekDays.Thursday, PartsOfDay.Evening, Time: null);
        await SeedStudentsAsync(services, studio.Id, new PlatformActorId(host.Id), evenings, cancellationToken).ConfigureAwait(false);

        await PublishUnlessOpenAsync(services, studio.Id, new PlatformActorId(host.Id), SoughtBySpaceOfTheCapture, evenings, cancellationToken).ConfigureAwait(false);

        if (await tenants.FindBySlugAsync(OfferingStudioSlug, cancellationToken).ConfigureAwait(false) is { } other
            && await users.FindByEmailAsync(DemoCollaborationScenario.HostEmail).ConfigureAwait(false) is { } otherHost)
            await PublishUnlessOpenAsync(services, other.Id, new PlatformActorId(otherHost.Id), SoughtByTheOtherSpace, evenings, cancellationToken).ConfigureAwait(false);
    }

    private static async Task SeedStudentsAsync(
        IServiceProvider services, TenantId studio, PlatformActorId host, SeekWhen evenings, CancellationToken cancellationToken)
    {
        var users = services.GetRequiredService<UserManager<FlowOSUser>>();
        var cities = services.GetRequiredService<ICityReference>();
        if (!cities.TryResolveLocality(DemandCity, out var city))
            throw new InvalidOperationException($"Demo seed failed (help demand): the city «{DemandCity}» is not in the reference list");

        await services.GetRequiredService<SetPractitionerLocationHandler>()
            .HandleAsync(new SetPractitionerLocationCommand(host, DemandCity), cancellationToken)
            .ConfigureAwait(false);

        foreach (var email in DemandStudents)
        {
            var student = await users.FindByEmailAsync(email).ConfigureAwait(false);
            var isNew = student is null;
            if (student is null)
            {
                student = FlowOSUser.CreatePlatformUser(SeedPhones.For(email), email);
                student.EmailConfirmed = true;
                student.PhoneNumberConfirmed = SeedPhones.IsSynthetic(student.PhoneNumber);
                var created = await users.CreateAsync(student, StudentPassword).ConfigureAwait(false);
                if (!created.Succeeded)
                    throw new InvalidOperationException($"Demo seed failed (help demand): {string.Join("; ", created.Errors.Select(e => e.Description))}");

                var newcomer = new PlatformActorId(student.Id);
                await services.GetRequiredService<ProvisionStudentProfileHandler>()
                    .HandleAsync(new ProvisionStudentProfileCommand(newcomer, email[..email.IndexOf('@', StringComparison.Ordinal)]), cancellationToken)
                    .ConfigureAwait(false);
                await services.GetRequiredService<SetStudentDisciplinePreferencesHandler>()
                    .HandleAsync(new SetStudentDisciplinePreferencesCommand(newcomer, [UnledDiscipline]), cancellationToken)
                    .ConfigureAwait(false);
            }

            var actor = new PlatformActorId(student.Id);
            await services.GetRequiredService<ResolveOrCreateLinkedClientHandler>()
                .HandleAsync(new ResolveOrCreateLinkedClientCommand(studio, actor, email), cancellationToken)
                .ConfigureAwait(false);

            if (!isNew)
                continue;

            await services.GetRequiredService<SeekSessionHandler>()
                .HandleAsync(new SeekSessionCommand(actor, PractitionerId: null, evenings, SessionFormat.Group, Note: null, StudioHint: null, SoughtByTheOtherSpace, new SeekPlace(city.Slug, DistrictSlug: null)), cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private static async Task PublishUnlessOpenAsync(
        IServiceProvider services, TenantId studio, PlatformActorId publisher, string discipline, SeekWhen when, CancellationToken cancellationToken)
    {
        var open = await services.GetRequiredService<ITeacherSeekRepository>().FindOpenAsync(studio, discipline, cancellationToken).ConfigureAwait(false);
        if (open is not null && !open.IsDue(services.GetRequiredService<TimeProvider>().GetUtcNow()))
            return;

        await services.GetRequiredService<PublishTeacherSeekRequestHandler>()
            .HandleAsync(
                new PublishTeacherSeekRequestCommand(studio, publisher, discipline, when, SessionFormat.Group, TeacherSeekArrangement.InSchedule, DemandCount: null),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task SeedHallsAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenants = services.GetRequiredService<ITenantRepository>();
        var terms = services.GetRequiredService<IRentalTermsRepository>();
        var halls = services.GetRequiredService<IStudioHallDirectory>();
        var setTerms = services.GetRequiredService<SetRentalTermsHandler>();

        if (await tenants.FindBySlugAsync(RulesStudioSlug, cancellationToken).ConfigureAwait(false) is { } rulesStudio
            && (await terms.ListForTenantAsync(rulesStudio.Id, cancellationToken).ConfigureAwait(false)).Count == 0)
        {
            await setTerms.HandleAsync(Command(rulesStudio.Id, hallId: null, isRentable: false), cancellationToken).ConfigureAwait(false);
        }

        if (await tenants.FindBySlugAsync(OfferingStudioSlug, cancellationToken).ConfigureAwait(false) is not { } offering
            || (await terms.ListForTenantAsync(offering.Id, cancellationToken).ConfigureAwait(false)).Count > 0)
            return;

        var hallId = (await halls.ListHallIdsAsync(offering.Id, cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        if (hallId == Guid.Empty)
            return;

        await setTerms.HandleAsync(Command(offering.Id, hallId: null, isRentable: false), cancellationToken).ConfigureAwait(false);
        await setTerms.HandleAsync(Command(offering.Id, hallId, isRentable: true), cancellationToken).ConfigureAwait(false);
    }

    private static SetRentalTermsCommand Command(TenantId tenantId, Guid? hallId, bool isRentable) =>
        new(
            tenantId,
            hallId,
            HourPriceKopecks,
            EveningPriceKopecks,
            RentalTerms.DefaultEveningFrom,
            RentalTerms.DefaultEveningToMinutes,
            WeekendAllDayEvening: false,
            ConfirmationMode.Manual,
            FreeCancelHours,
            FreeForActorIds: [],
            RentalHours.AllDay,
            isRentable,
            MinimumMinutes: 60);
}
