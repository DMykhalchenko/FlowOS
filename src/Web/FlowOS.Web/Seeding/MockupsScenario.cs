// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Media;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using ActCommitKind = FlowOS.Modules.Attendance.Domain.ValueObjects.CommitKind;
using ActSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;
using ActSubject = FlowOS.Modules.Attendance.Domain.ValueObjects.TrustSubjectRef;

namespace FlowOS.Web.Seeding;

// #7289 / D12-MOCKUPS — the data the first v3.1 mockup wave is drawn on (docs/ui/redesign/mockup-wave-1.md).
// A separate profile (`FLOWOS_SEED_PROFILE=mockups`): `demo` is not touched, and the two do not share tenants.
//
// Deterministic: fixed names and emails, every date measured from the Monday of the current week in the
// studio's own clock, photos from the repository's SeedAssets. No `Probe…`/`PROBE*` rows.
//
// What it deliberately does NOT contain: `Hybrid` format and a paused class — neither exists in the domain yet
// (HO steps 3a/3b), so the mockups draw those states by hand.
//
// Idempotent: skips when the studio's slug already exists, so a re-run is a no-op.
internal sealed class MockupsScenario : ISeedScenario
{
    internal const string Slug = "mock-prostir";
    internal const string EmptySlug = "mock-prostir-empty";

    internal const string HostEmail = "mock.host@mockups.flowos.ua";
    internal const string TeacherEmail = "mock.teacher@mockups.flowos.ua";
    internal const string StudentEmail = "mock.student@mockups.flowos.ua";
    internal const string HostWithoutProfileEmail = "mock.hostnp@mockups.flowos.ua";

    // The only account that still gets the passkey offer (docs/ui/redesign/mockup-wave-1.md M1-8): the banner
    // is bottom-anchored and covers feed rows, so every other account has it dismissed far into the future.
    internal const string PasskeyOfferEmail = "mock.passkey@mockups.flowos.ua";

    internal static readonly string[] OtherStudentEmails =
    [
        "mock.s1@mockups.flowos.ua", "mock.s2@mockups.flowos.ua", "mock.s3@mockups.flowos.ua",
        "mock.s4@mockups.flowos.ua", "mock.s5@mockups.flowos.ua",
    ];

    private static readonly string[] OtherStudentNames =
        ["Софія Ткаченко", "Назар Лисенко", "Олена Гнатюк", "Тарас Мороз", "Ірина Савчук"];

    // Portraits are CC0 stock photos of private people (SeedAssets/ATTRIBUTION.md) and match the name's gender.
    // None of `instructor-*` is used here: those are not portraits of anyone this seed invents.
    private const string HostPortrait = "collab-3.jpg";
    private const string TeacherPortrait = "solo-1.jpg";
    private const string StudentPortrait = "student-3.jpg";
    private const string PasskeyStudentPortrait = "collab-1.jpg";

    // Indexed like OtherStudentNames: Софія, Назар, Олена, Тарас, Ірина.
    private static readonly string[] OtherStudentPortraits =
        ["student-2.jpg", "student-1.jpg", "renter-1.jpg", "renter-3.jpg", "student-5.jpg"];

    public string Name => "mockups-v31";

    // One teaching slot of the studio's week. `Day` counts from Monday of this week (0 = Monday; negative = the week before).
    private sealed record ClassSpec(
        int Day, int Hour, int Minute, int Minutes, string Title, string Discipline, int Hall, int Instructor,
        int Capacity, ClassState State, string Cover);

    private enum ClassState { Open, Draft, Cancelled, Full, Completed, Online }

    // Halls: 0 = «Світлий зал» (14), 1 = «Камерний зал» (8). Instructors: 0 = the host, 1 = the independent
    // teacher (has an account), 2 = a studio instructor with no account.
    private static readonly ClassSpec[] Week =
    [
        new(0, 8, 0, 60, "Свіжий ранок: хатха", "Hatha", 0, 0, 12, ClassState.Completed, "cover-1.jpg"),
        new(0, 19, 0, 75, "Вечірня виньяса", "Vinyasa", 0, 1, 12, ClassState.Completed, "cover-2.jpg"),
        new(1, 10, 0, 55, "Mat Pilates", "Pilates", 1, 2, 8, ClassState.Open, "cover-3.jpg"),
        new(1, 19, 0, 60, "Yin та розслаблення", "Yin", 0, 1, 14, ClassState.Open, "cover-4.jpg"),
        new(2, 8, 0, 60, "Ранкова хатха", "Hatha", 0, 0, 12, ClassState.Open, "cover-1.jpg"),
        new(2, 18, 30, 55, "Pilates для спини", "Pilates", 1, 2, 4, ClassState.Full, "cover-5.jpg"),
        new(3, 10, 0, 45, "Ранкова медитація", "Meditation", 0, 0, 14, ClassState.Draft, "cover-6.jpg"),
        new(3, 19, 0, 75, "Ashtanga", "Ashtanga", 0, 1, 12, ClassState.Cancelled, "cover-2.jpg"),
        new(4, 8, 0, 60, "Хатха онлайн", "Hatha", 0, 0, 30, ClassState.Online, "cover-1.jpg"),
        new(4, 18, 0, 60, "Виньяса-флоу", "Vinyasa", 0, 1, 12, ClassState.Open, "cover-2.jpg"),
        new(5, 10, 30, 90, "Yin-ретрит вихідного дня", "Yin", 0, 0, 14, ClassState.Open, "cover-4.jpg"),
        new(5, 17, 0, 60, "Restorative", "Restorative", 1, 2, 8, ClassState.Open, "cover-6.jpg"),
        // Last week's — always in the past, whatever the weekday today is — so the student always has three
        // attended classes behind her (Day < 0 means «the week before»).
        new(-6, 18, 30, 60, "Хатха для початківців", "Hatha", 0, 1, 12, ClassState.Completed, "cover-1.jpg"),
        new(-4, 10, 0, 60, "Pilates для початківців", "Pilates", 1, 2, 8, ClassState.Completed, "cover-3.jpg"),
        new(-2, 19, 0, 60, "Yin для глибокого сну", "Yin", 0, 1, 14, ClassState.Completed, "cover-4.jpg"),
        // The two that spill into next week so the feed always has something ahead of «now».
        new(7, 8, 0, 60, "Ранкова хатха", "Hatha", 0, 0, 12, ClassState.Open, "cover-1.jpg"),
        new(8, 19, 0, 60, "Mat Pilates", "Pilates", 1, 2, 8, ClassState.Open, "cover-3.jpg"),
    ];

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenants = services.GetRequiredService<ITenantRepository>();
        if (await tenants.FindBySlugAsync(Slug, cancellationToken).ConfigureAwait(false) is not null)
            return;

        var watermark = await DemoPeople.OutboxWatermarkAsync(services, cancellationToken).ConfigureAwait(false);
        var studioTime = services.GetRequiredService<StudioTime>();
        var now = DateTimeOffset.UtcNow;

        // ── the studio ────────────────────────────────────────────────────────────────────────────
        var tenantId = TenantId.New();
        await tenants.AddAsync(Tenant.Create(tenantId, "Простір Дихання", Slug), cancellationToken).ConfigureAwait(false);
        await tenants.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await services.GetRequiredService<UpdateStudioSettingsHandler>()
            .HandleAsync(new UpdateStudioSettingsCommand(
                tenantId, Actor: "seed", StreetAddress: "вул. Сагайдачного, 12", AddressLocality: "Київ",
                Telephone: "+380441234567", GoogleBusinessProfileUrl: null, TimeZoneId: "Europe/Kyiv",
                Coordinates: GeoCoordinates.Create(50.4659, 30.5155)), cancellationToken).ConfigureAwait(false);

        await services.GetRequiredService<SetDisciplinesWelcomedHandler>()
            .HandleAsync(new SetDisciplinesWelcomedCommand(
                tenantId, ["Hatha", "Vinyasa", "Pilates", "Yin", "Meditation", "Ashtanga", "Restorative"], "seed"),
                cancellationToken).ConfigureAwait(false);

        await services.GetRequiredService<SetStudioAboutHandler>()
            .HandleAsync(new SetStudioAboutCommand(tenantId,
                "Камерна студія в центрі Подолу: два зали, ранкова практика та вечірні класи для різного рівня. "
                + "Працюємо малими групами, щоб бачити кожного."), cancellationToken).ConfigureAwait(false);

        var uploads = services.GetRequiredService<MediaUploadService>();
        if (SeedImages.Read(SeedImages.SyntezLogo) is { } logo)
        {
            var logoRef = await uploads.UploadAsync(logo, MediaScope.ForPublicTenant(tenantId), cancellationToken).ConfigureAwait(false);
            await services.GetRequiredService<SetTenantLogoHandler>()
                .HandleAsync(new SetTenantLogoCommand(tenantId, logoRef.Key), cancellationToken).ConfigureAwait(false);
        }

        var addTenantPhoto = services.GetRequiredService<AddTenantGalleryItemHandler>();
        foreach (var file in SeedImages.GallerySlice(1, 6))
        {
            if (SeedImages.Read(file) is not { } image)
                continue;
            var mediaRef = await uploads.UploadAsync(image, MediaScope.ForPublicTenant(tenantId), cancellationToken).ConfigureAwait(false);
            await addTenantPhoto.HandleAsync(new AddTenantGalleryItemCommand(tenantId, mediaRef), cancellationToken).ConfigureAwait(false);
        }

        // Pro for the studio: the online class below needs it, and a mockup of a Pro surface should look like one.
        await services.GetRequiredService<GrandfatherProTrialHandler>()
            .GrantAsync([SubscriptionSubject.Studio(tenantId)], now, TimeSpan.FromDays(365), cancellationToken)
            .ConfigureAwait(false);

        // ── halls (two, with photos) ──────────────────────────────────────────────────────────────
        var createHall = services.GetRequiredService<CreateHallHandler>();
        var bright = await createHall.HandleAsync(new CreateHallCommand(
                tenantId, "Світлий зал", 14, Equipment: "Килимки · блоки · ремені",
                PhotoUrl: await DemoPeople.UploadCoverAsync(services, tenantId, SeedImages.HallPhotos[0], cancellationToken).ConfigureAwait(false),
                DisciplinesWelcomed: ["Hatha", "Vinyasa", "Yin", "Meditation", "Ashtanga"]), cancellationToken).ConfigureAwait(false);
        var small = await createHall.HandleAsync(new CreateHallCommand(
                tenantId, "Камерний зал", 8, Equipment: "Реформери · килимки",
                PhotoUrl: await DemoPeople.UploadCoverAsync(services, tenantId, SeedImages.HallPhotos[1], cancellationToken).ConfigureAwait(false),
                DisciplinesWelcomed: ["Pilates", "Restorative"]), cancellationToken).ConfigureAwait(false);
        var halls = new[] { bright, small };

        // ── people ────────────────────────────────────────────────────────────────────────────────
        var host = await DemoPeople.CreatePractitionerAsync(
            services, HostEmail, "Олена Коваль", ["Hatha", "Vinyasa", "Yin"], tenantId,
            HostPortrait, SeedImages.GallerySlice(2, 6), cancellationToken).ConfigureAwait(false);
        await DescribePractitionerAsync(
            services, host.ActorId, "Керую студією та веду ранкову практику. Хатха, виньяса, йин — для тих, хто хоче рухатись уважно.",
            2012, cancellationToken).ConfigureAwait(false);

        var teacher = await DemoPeople.CreatePractitionerAsync(
            services, TeacherEmail, "Марія Бондар", ["Hatha", "Vinyasa", "Pilates", "Yin"], hostTenantId: null,
            TeacherPortrait, SeedImages.GallerySlice(3, 6), cancellationToken).ConfigureAwait(false);
        await DescribePractitionerAsync(
            services, teacher.ActorId,
            "Практикую понад десять років. Працюю з дихальним ритмом, спиною та м'яким переходом між позами.",
            2014, cancellationToken).ConfigureAwait(false);
        await services.GetRequiredService<SetPractitionerSocialLinksHandler>()
            .HandleAsync(new SetPractitionerSocialLinksCommand(teacher.ActorId, new Dictionary<SocialNetwork, string?>
            {
                [SocialNetwork.Instagram] = "@maria.bondar.yoga",
                [SocialNetwork.Telegram] = "@maria_bondar_yoga",
                [SocialNetwork.Facebook] = "maria.bondar.yoga",
                [SocialNetwork.TikTok] = "@maria.bondar.yoga",
                [SocialNetwork.YouTube] = "@mariabondaryoga",
                // Viber and a website have no handle namespace: an absolute https URL is all they accept.
                [SocialNetwork.Viber] = "https://invite.viber.com/?g2=mockupsmariabondar",
                [SocialNetwork.Website] = "https://maria-bondar.example.com",
            }), cancellationToken).ConfigureAwait(false);

        // The roster: the host herself, the independent teacher (who has an account), and one instructor
        // with none — so a class can name a person who cannot sign in.
        var hostInstructor = await DemoPeople.EnsureHostOnRosterAsync(
            services, tenantId, HostEmail, HostPortrait, cancellationToken).ConfigureAwait(false);
        var createInstructor = services.GetRequiredService<CreateStudioInstructorHandler>();
        var teacherInstructor = await createInstructor
            .HandleAsync(new CreateStudioInstructorCommand(tenantId, "Марія Бондар"), cancellationToken).ConfigureAwait(false);
        await services.GetRequiredService<LinkInstructorActorHandler>()
            .HandleAsync(new LinkInstructorActorCommand(tenantId, new StudioInstructorId(teacherInstructor.Id), teacher.ActorId), cancellationToken)
            .ConfigureAwait(false);
        var guestInstructor = await createInstructor
            .HandleAsync(new CreateStudioInstructorCommand(tenantId, "Катерина Лис"), cancellationToken).ConfigureAwait(false);
        var instructors = new StudioInstructorId?[]
        {
            hostInstructor, new StudioInstructorId(teacherInstructor.Id), new StudioInstructorId(guestInstructor.Id),
        };

        var student = await DemoPeople.CreateStudentAsync(
            services, StudentEmail, "Анна Шевчук", StudentPortrait, cancellationToken).ConfigureAwait(false);
        await services.GetRequiredService<SetStudentLocationHandler>()
            .HandleAsync(new SetStudentLocationCommand(student, "Київ"), cancellationToken).ConfigureAwait(false);
        await services.GetRequiredService<SetStudentDisciplinePreferencesHandler>()
            .HandleAsync(new SetStudentDisciplinePreferencesCommand(student, ["Hatha", "Pilates", "Yin"]), cancellationToken)
            .ConfigureAwait(false);

        var others = new List<PlatformActorId>();
        for (var i = 0; i < OtherStudentEmails.Length; i++)
            others.Add(await DemoPeople.CreateStudentAsync(
                services, OtherStudentEmails[i], OtherStudentNames[i], OtherStudentPortraits[i],
                cancellationToken).ConfigureAwait(false));

        // Three followers of the teacher, and two subscriptions of the student.
        var follow = services.GetRequiredService<FollowActorHandler>();
        foreach (var follower in others.Take(3))
            await follow.HandleAsync(new FollowActorCommand(follower, teacher.ActorId), cancellationToken).ConfigureAwait(false);
        await follow.HandleAsync(new FollowActorCommand(student, teacher.ActorId), cancellationToken).ConfigureAwait(false);
        await follow.HandleAsync(new FollowActorCommand(student, host.ActorId), cancellationToken).ConfigureAwait(false);

        // ── clients, plans, membership, trial ─────────────────────────────────────────────────────
        var createClient = services.GetRequiredService<CreateClientHandler>();
        await createClient.HandleAsync(new CreateClientCommand(tenantId, "Віра", "Андрущенко", "vira.a@mockups.flowos.ua", null, GdprConsentGiven: true), cancellationToken)
            .ConfigureAwait(false);
        await createClient.HandleAsync(new CreateClientCommand(tenantId, "Дмитро", "Кравець", null, "+380671112233", GdprConsentGiven: true), cancellationToken)
            .ConfigureAwait(false);

        var createPlan = services.GetRequiredService<CreateMembershipPlanHandler>();
        await createPlan.HandleAsync(new CreateMembershipPlanCommand(tenantId, "Абонемент на 8 занять", 8, false, 60, 120_000), cancellationToken)
            .ConfigureAwait(false);
        await createPlan.HandleAsync(new CreateMembershipPlanCommand(tenantId, "Безліміт на місяць", 0, true, 30, 180_000), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<SetTrialClassPolicyHandler>()
            .HandleAsync(new SetTrialClassPolicyCommand(tenantId, Enabled: true, TrialPricingMode.Free, DiscountedPriceKopecks: null),
                cancellationToken).ConfigureAwait(false);

        var resolveClient = services.GetRequiredService<ResolveOrCreateLinkedClientHandler>();
        var studentClient = await resolveClient
            .HandleAsync(new ResolveOrCreateLinkedClientCommand(tenantId, student, StudentEmail), cancellationToken).ConfigureAwait(false);
        var otherClients = new List<ClientId>();
        for (var i = 0; i < others.Count; i++)
        {
            var linked = await resolveClient
                .HandleAsync(new ResolveOrCreateLinkedClientCommand(tenantId, others[i], OtherStudentEmails[i]), cancellationToken)
                .ConfigureAwait(false);
            otherClients.Add(new ClientId(linked.Value));
        }

        var membership = await services.GetRequiredService<CreateMembershipHandler>()
            .HandleAsync(new CreateMembershipCommand(
                tenantId, new MembershipClientId(studentClient.Value), "Абонемент на 8 занять", Visits: 8,
                now.AddDays(-14), now.AddDays(46)), cancellationToken).ConfigureAwait(false);

        // ── the week ──────────────────────────────────────────────────────────────────────────────
        var monday = studioTime.Today.AddDays(-(((int)studioTime.Today.DayOfWeek + 6) % 7));
        var create = services.GetRequiredService<CreateScheduleSlotHandler>();
        var createPast = services.GetRequiredService<CreateHistoricalScheduleSlotHandler>();
        var cancel = services.GetRequiredService<CancelSlotHandler>();
        var book = services.GetRequiredService<CreateBookingHandler>();
        var joinWaitlist = services.GetRequiredService<JoinWaitlistHandler>();
        var attended = 0;
        var studentBooked = 0;

        foreach (var spec in Week)
        {
            var start = studioTime.StartOfDay(monday.AddDays(spec.Day)).AddHours(spec.Hour).AddMinutes(spec.Minute);
            var end = start.AddMinutes(spec.Minutes);
            var cover = await DemoPeople.UploadCoverAsync(services, tenantId, spec.Cover, cancellationToken).ConfigureAwait(false);
            var hall = halls[spec.Hall];
            var instructor = instructors[spec.Instructor];
            var isPast = start <= now;

            if (isPast)
            {
                // A class that already happened has to come through the seed-only historical route and be
                // conducted through the domain path (Open → present → Seal), never by writing rows.
                var past = await createPast.HandleAsync(new CreateHistoricalScheduleSlotCommand(
                        tenantId, spec.Title, start, end, spec.Capacity, spec.Discipline,
                        HallId: hall, InstructorId: instructor, CoverImageUrl: cover), cancellationToken).ConfigureAwait(false);
                if (spec.State is ClassState.Completed or ClassState.Open or ClassState.Full or ClassState.Online)
                {
                    var roster = new List<PlatformActorId> { others[attended % others.Count] };
                    if (spec.Day < 0)
                        roster.Add(student);
                    attended++;
                    await ConductAsync(services, tenantId, past.Id, end, spec.Discipline, host.ActorId,
                        spec.Instructor == 1 ? teacher.ActorId : null, roster, cancellationToken).ConfigureAwait(false);
                }

                continue;
            }

            var slot = await create.HandleAsync(new CreateScheduleSlotCommand(
                    tenantId, spec.Title, start, end, spec.Capacity, spec.Discipline,
                    HallId: spec.State == ClassState.Online ? null : hall, InstructorId: instructor, CoverImageUrl: cover,
                    OpenForBooking: spec.State != ClassState.Draft,
                    Format: spec.State == ClassState.Online ? ClassFormat.Online : ClassFormat.InPerson,
                    MeetingLink: spec.State == ClassState.Online ? "https://meet.example.com/prostir-dykhannia" : null),
                cancellationToken).ConfigureAwait(false);

            if (spec.State == ClassState.Cancelled)
            {
                await cancel.HandleAsync(new CancelSlotCommand(tenantId, new ScheduleSlotId(slot.Id), "host.cancelled"), cancellationToken)
                    .ConfigureAwait(false);
                continue;
            }

            if (spec.State == ClassState.Draft)
                continue;

            if (spec.State == ClassState.Full)
            {
                for (var i = 0; i < spec.Capacity; i++)
                    await BookAsync(book, tenantId, otherClients[i % otherClients.Count], slot.Id, spec.Capacity, start, null, cancellationToken)
                        .ConfigureAwait(false);
                await joinWaitlist.HandleAsync(new JoinWaitlistCommand(
                        tenantId, new ClientId(studentClient.Value), new SlotId(slot.Id), spec.Capacity, start,
                        SlotStatusIsBookingOpen: true, BookerIsSlotInstructor: false), cancellationToken).ConfigureAwait(false);
                continue;
            }

            // The student's four bookings of the week land on the first four future open classes; the rest
            // get one or two other people so the roster is not empty and not full.
            if (studentBooked < 4 && spec.State == ClassState.Open)
            {
                await BookAsync(book, tenantId, new ClientId(studentClient.Value), slot.Id, spec.Capacity, start,
                    studentBooked == 0 ? membership.Id : null, cancellationToken).ConfigureAwait(false);
                studentBooked++;
            }

            await BookAsync(book, tenantId, otherClients[spec.Day % otherClients.Count], slot.Id, spec.Capacity, start, null, cancellationToken)
                .ConfigureAwait(false);
        }

        // ── the teacher's own classes (no studio) ─────────────────────────────────────────────────
        string[] places = ["Київ, парк «Шевченка»", "Київ, Маріїнський парк", "Київ, ботанічний сад ім. Фоміна"];
        for (var i = 0; i < 3; i++)
        {
            var start = studioTime.StartOfDay(monday.AddDays(1 + 2 * i)).AddHours(7).AddMinutes(30);
            if (start <= now)
                start = start.AddDays(7);
            await create.HandleAsync(new CreateScheduleSlotCommand(
                    TenantId: null, i == 1 ? "Yin на траві" : "Ранкова практика в парку", start, start.AddMinutes(75), 10,
                    i == 1 ? "Yin" : "Hatha", CreatedByActorId: teacher.ActorId, Location: places[i],
                    CoverImageUrl: null), cancellationToken).ConfigureAwait(false);
        }

        // ── a host with a name and no practitioner profile, owning a studio with no schedule ─────
        await SeedHostWithoutProfileAsync(services, cancellationToken).ConfigureAwait(false);

        // ── the account that keeps the passkey offer (the bottom-zone artboard) ──────────────────
        var passkeyStudent = await DemoPeople.CreateStudentAsync(
            services, PasskeyOfferEmail, "Дарина Остапчук", PasskeyStudentPortrait, cancellationToken).ConfigureAwait(false);
        // Without chosen disciplines the student is sent to the disciplines gate instead of the feed (#6959),
        // and the banner this account exists for is never reached.
        await services.GetRequiredService<SetStudentDisciplinePreferencesHandler>()
            .HandleAsync(new SetStudentDisciplinePreferencesCommand(passkeyStudent, ["Hatha", "Yin"]), cancellationToken)
            .ConfigureAwait(false);
        await follow.HandleAsync(new FollowActorCommand(passkeyStudent, teacher.ActorId), cancellationToken).ConfigureAwait(false);
        await follow.HandleAsync(new FollowActorCommand(passkeyStudent, host.ActorId), cancellationToken).ConfigureAwait(false);
        await SuppressPasskeyOfferAsync(
            services, [HostEmail, TeacherEmail, StudentEmail, HostWithoutProfileEmail, .. OtherStudentEmails], cancellationToken)
            .ConfigureAwait(false);

        await DemoPeople.DrainOutboxAsync(services, watermark, cancellationToken).ConfigureAwait(false);
    }

    // The offer is an account-side state (PasskeyPromptClient.ShouldOfferAsync reads PasskeyOfferDismissedUntil), so the
    // seed sets it through the domain method instead of hiding the banner in the page.
    private static async Task SuppressPasskeyOfferAsync(
        IServiceProvider services, IEnumerable<string> emails, CancellationToken cancellationToken)
    {
        var users = services.GetRequiredService<UserManager<FlowOSUser>>();
        var until = DateTimeOffset.UtcNow.AddYears(5);
        foreach (var email in emails)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var user = await users.FindByEmailAsync(email).ConfigureAwait(false)
                ?? throw new InvalidOperationException($"Mockups seed: account {email} not found when dismissing the passkey offer");
            user.DismissPasskeyOffer(until);
            var updated = await users.UpdateAsync(user).ConfigureAwait(false);
            if (!updated.Succeeded)
                throw new InvalidOperationException(
                    $"Mockups seed failed (passkey offer for {email}): {string.Join("; ", updated.Errors.Select(e => e.Description))}");
        }
    }

    private static async Task DescribePractitionerAsync(
        IServiceProvider services, PlatformActorId actor, string bio, int practiceSince, CancellationToken cancellationToken)
    {
        await services.GetRequiredService<SetPractitionerBioHandler>()
            .HandleAsync(new SetPractitionerBioCommand(actor, bio), cancellationToken).ConfigureAwait(false);
        await services.GetRequiredService<SetPractitionerPracticeSinceHandler>()
            .HandleAsync(new SetPractitionerPracticeSinceCommand(actor, practiceSince), cancellationToken).ConfigureAwait(false);
        await services.GetRequiredService<SetPractitionerLocationHandler>()
            .HandleAsync(new SetPractitionerLocationCommand(actor, "Київ"), cancellationToken).ConfigureAwait(false);
    }

    private static Task BookAsync(
        CreateBookingHandler book, TenantId tenantId, ClientId client, Guid slotId, int capacity, DateTimeOffset start,
        Guid? membershipId, CancellationToken cancellationToken) =>
        book.HandleAsync(new CreateBookingCommand(
                tenantId, client, new SlotId(slotId), capacity, TenantSuspended: false, BookerIsSlotInstructor: false,
                SlotStartUtc: start, SlotStatusIsBookingOpen: true, MembershipId: membershipId),
            cancellationToken);

    // Conducted through the real domain path the host's roster screen uses (Open → each part present → Seal).
    private static async Task ConductAsync(
        IServiceProvider services, TenantId tenantId, Guid slotId, DateTimeOffset expectedEndAt, string discipline,
        PlatformActorId host, PlatformActorId? teacher, IReadOnlyList<PlatformActorId> students, CancellationToken cancellationToken)
    {
        var hostSubject = ActSubject.From(host);
        // A host who teaches the class herself, or an instructor with no account, has no separate teacher part:
        // the same subject cannot hold both the host and the teacher role in one act (act.subject_already_holds_role).
        ActSubject? teacherSubject = teacher is { } t ? ActSubject.From(t) : null;
        var studentSubjects = students.Select(ActSubject.From).ToList();

        var occurrence = await services.GetRequiredService<OpenActOccurrenceHandler>()
            .HandleAsync(new OpenActOccurrenceCommand(
                tenantId, new ActSlotId(slotId), hostSubject, expectedEndAt, discipline, teacherSubject, studentSubjects),
                cancellationToken).ConfigureAwait(false);
        var occurrenceId = new FlowOS.Modules.Attendance.Domain.ValueObjects.ActOccurrenceId(occurrence.OccurrenceId);

        if (teacherSubject is { } expectedTeacher)
            await services.GetRequiredService<RecordTeacherPresentHandler>()
                .HandleAsync(new RecordTeacherPresentCommand(tenantId, occurrenceId, expectedTeacher, hostSubject), cancellationToken)
                .ConfigureAwait(false);
        var recordStudent = services.GetRequiredService<RecordStudentPresentHandler>();
        foreach (var subject in studentSubjects)
            await recordStudent
                .HandleAsync(new RecordStudentPresentCommand(tenantId, occurrenceId, subject, hostSubject, ActCommitKind.Booked), cancellationToken)
                .ConfigureAwait(false);
        await services.GetRequiredService<SealActOccurrenceHandler>()
            .HandleAsync(new SealActOccurrenceCommand(tenantId, occurrenceId, hostSubject), cancellationToken).ConfigureAwait(false);
    }

    private static async Task SeedHostWithoutProfileAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenants = services.GetRequiredService<ITenantRepository>();
        var tenantId = TenantId.New();
        await tenants.AddAsync(Tenant.Create(tenantId, "Студія Вітер", EmptySlug), cancellationToken).ConfigureAwait(false);
        await tenants.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await services.GetRequiredService<UpdateStudioSettingsHandler>()
            .HandleAsync(new UpdateStudioSettingsCommand(
                tenantId, Actor: "seed", StreetAddress: "вул. Хрещатик, 22", AddressLocality: "Київ", Telephone: "+380441234567",
                GoogleBusinessProfileUrl: null, TimeZoneId: "Europe/Kyiv",
                Coordinates: GeoCoordinates.Create(50.4501, 30.5234)), cancellationToken).ConfigureAwait(false);

        await services.GetRequiredService<CreateHallHandler>()
            .HandleAsync(new CreateHallCommand(tenantId, "Основний зал", 10, Equipment: null,
                PhotoUrl: await DemoPeople.UploadCoverAsync(services, tenantId, SeedImages.HallPhotos[2], cancellationToken).ConfigureAwait(false)),
                cancellationToken).ConfigureAwait(false);

        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();
        var roleManager = services.GetRequiredService<RoleManager<FlowOSRole>>();
        var user = FlowOSUser.CreateTenantUser(SeedPhones.For(HostWithoutProfileEmail), tenantId, HostWithoutProfileEmail);
        user.EmailConfirmed = true;
        user.PhoneNumberConfirmed = SeedPhones.IsSynthetic(user.PhoneNumber);
        var created = await userManager.CreateAsync(user, DemoPeople.Password).ConfigureAwait(false);
        if (!created.Succeeded)
            throw new InvalidOperationException(
                $"Mockups seed failed (host without profile): {string.Join("; ", created.Errors.Select(e => e.Description))}");
        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Host).ConfigureAwait(false))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Host)).ConfigureAwait(false);
        await userManager.AddToRoleAsync(user, FlowOSRoles.Host).ConfigureAwait(false);

        // A named person with a face, but no PractitionerProfile: the name lives on the student profile.
        await services.GetRequiredService<ProvisionStudentProfileHandler>()
            .HandleAsync(new ProvisionStudentProfileCommand(new PlatformActorId(user.Id), "Андрій Мельник"), cancellationToken)
            .ConfigureAwait(false);
    }
}
