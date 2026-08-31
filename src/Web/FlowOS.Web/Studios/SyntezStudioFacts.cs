// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;

namespace FlowOS.Web.Studios;

// THE «СИНТЕЗ» STUDIO, STATED ONCE (#4328).
//
// Two callers now compose this studio and they must not drift: `ReferenceSyntezScenario` lays it down on
// staging as the эталон fixture, and `SyntezProductionProvisioner` lays it down on production for the real
// launch. The facts are the same studio either way — the address is one address — so they live here and
// neither caller carries its own copy. What differs between the two is IDENTITY (a fixture host with a
// hard-coded password vs. a real account that registered through the product's own door), and identity is
// exactly what this file does not hold.
//
// The content below was read off STAGING on 2026-08-23, not off the previous seed, because the seed had
// already drifted from what the studio actually publishes: `pro-prostir` gained a fourth section and a CTA
// in /admin, and two whole pages — «Перший візит» and «Ціни» — were authored there and existed in no
// committed artifact at all. A fixture that cannot reproduce the thing it is a fixture of is the defect
// #3653/#3721/#3724 kept finding one field at a time; this is the same finding at page scale.
internal static class SyntezStudioFacts
{
    internal const string TenantName = "Синтез";
    internal const string Slug = "syntez";
    internal const string HostName = "Маргарита Михальченко";

    // #3898 — the tenant was originally seeded as `sintez` and carried that slug for months.
    internal const string LegacySlug = "sintez";

    // вул. Юрківська, 28, Київ. The house number was confirmed by the owner on 2026-08-06. The street is
    // spelled as STAGING holds it («Юрківська вулиця, 28» — the form the address picker produced), not as
    // the first seed typed it: the storefront shows this string, and the two spellings would otherwise
    // make production and staging render different addresses for one building.
    internal const string StreetAddress = "Юрківська вулиця, 28";
    internal const string AddressLocality = "Київ";
    internal const string TimeZoneId = "Europe/Kyiv";

    // The studio's own published number (#3662). Booking does not open until 28.08, so calling is the
    // single contact path of the launch, not a detail.
    internal const string Telephone = "+380633401101";

    internal const string HallName = "Головний зал";
    internal const int HallCapacity = 12;
    internal const string HallEquipment = "Килимки · чаша · дошка з цвяхами · чайна церемонія";

    // The hall welcomes Hatha; the STUDIO welcomes three (#2866's tenant-level gate, widened by the owner
    // in /admin/settings/disciplines). The two lists are different questions and are deliberately not one
    // constant. Every name must exist in the discipline taxonomy or SetDisciplinesWelcomedHandler drops it
    // silently and the admin gate comes straight back.
    internal static readonly string[] HallDisciplinesWelcomed = ["Hatha"];

    // What the founder herself teaches, on her practitioner profile — the same name, but a different
    // question from what the hall or the studio WELCOMES, so it is its own constant rather than an index
    // into one of the lists above.
    internal const string PractitionerDiscipline = "Hatha";
    internal const string PractitionerDisciplineCategory = "Yoga";
    // #4754 — the studio does not teach Hot Yoga; the seed had it wrong from the start. Fixing this
    // constant only changes what a FUTURE provisioning run (a fresh tenant) fills in — ApplyStudioDisciplinesAsync
    // is a one-time top-up that only fires while the list is empty, so a tenant already topped up (staging,
    // and production per the bug report) keeps its stored "Hot Yoga" until corrected through the same admin
    // gate a host would use (SetDisciplinesWelcomedHandler / /admin/settings/disciplines) — never by editing
    // the row directly (ADR-0007).
    internal static readonly string[] StudioDisciplinesWelcomed = ["Hatha", "Meditation"];

    // #3745 — the owner ruling of 2026-08-06: the storefront shows the schedule from 15.08, booking
    // acceptance opens on 28.08, studio-local midnight.
    internal static readonly DateOnly BookingOpensDate = new(2026, 8, 28);

    /// <summary>
    /// The booking gate as an instant, resolved against the studio's own time zone. Pure, so the one thing
    /// worth getting wrong here — midnight in Kyiv is not midnight in UTC — is unit-testable without a
    /// database.
    /// </summary>
    internal static DateTimeOffset BookingOpensAtUtc(string timeZoneId)
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(
            timeZoneId == Tenant.DefaultTimeZoneId ? TimeZoneId : timeZoneId);
        var localMidnight = BookingOpensDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(localMidnight, tz);
    }

    /// <summary>
    /// The studio-settings top-up for one tenant: which command to issue, or <c>null</c> when every field
    /// this composition owns is already filled. Fill-if-missing, never overwrite — the owner edits these in
    /// /admin/settings and a re-run must not revert her. Every field the command carries is passed through:
    /// omitting one wipes the stored value (#3519).
    /// </summary>
    internal static UpdateStudioSettingsCommand? StudioSettingsTopUpFor(Tenant tenant)
    {
        var telephone = FillIfMissing(tenant.Telephone, Telephone);
        var streetAddress = FillIfMissing(tenant.StreetAddress, StreetAddress);
        var addressLocality = FillIfMissing(tenant.AddressLocality, AddressLocality);
        // TimeZoneId is non-nullable and starts at the platform default, so "missing" means "still UTC".
        var timeZoneId = tenant.TimeZoneId == Tenant.DefaultTimeZoneId ? TimeZoneId : tenant.TimeZoneId;

        if (telephone == tenant.Telephone
            && streetAddress == tenant.StreetAddress
            && addressLocality == tenant.AddressLocality
            && timeZoneId == tenant.TimeZoneId)
        {
            return null;
        }

        return new UpdateStudioSettingsCommand(
            tenant.Id, Actor: "provisioning", StreetAddress: streetAddress, AddressLocality: addressLocality,
            Telephone: telephone, GoogleBusinessProfileUrl: tenant.GoogleBusinessProfileUrl,
            TimeZoneId: timeZoneId,
            // No coordinates of its own: this composition types an address, it does not pick a Places
            // suggestion, and a hand-written lat/lng would be fabricated precision (backfill is #3520).
            Coordinates: tenant.Coordinates);
    }

    /// <summary>
    /// The booking-gate top-up — <c>null</c> once the field is set, by this composition or later by hand.
    /// </summary>
    internal static SetTenantBookingGateCommand? BookingGateTopUpFor(Tenant tenant)
        => tenant.BookingOpensAtUtc is not null
            ? null
            : new SetTenantBookingGateCommand(tenant.Id, BookingOpensAtUtc(tenant.TimeZoneId));

    /// <summary>
    /// The hall top-up — <c>null</c> once every field this composition owns is filled.
    /// <paramref name="photoUrlIfMissing"/> is precomputed by the caller (a media upload is IO, not a pure
    /// decision) and is used only when the hall has no photo. Capacity is never topped up: it is a required
    /// int with no "unset" state, so an automatic top-up could not tell the seeded value from a resize the
    /// host made in /admin and would silently revert her.
    /// </summary>
    internal static UpdateHallCommand? HallTopUpFor(Hall hall, string? photoUrlIfMissing)
    {
        var equipment = FillIfMissing(hall.Equipment, HallEquipment);
        var photoUrl = string.IsNullOrWhiteSpace(hall.PhotoUrl) ? photoUrlIfMissing : hall.PhotoUrl;
        var disciplinesWelcomed = hall.DisciplinesWelcomed.Count == 0
            ? (IReadOnlyList<string>)HallDisciplinesWelcomed
            : hall.DisciplinesWelcomed;

        if (equipment == hall.Equipment
            && photoUrl == hall.PhotoUrl
            && disciplinesWelcomed.SequenceEqual(hall.DisciplinesWelcomed))
        {
            return null;
        }

        return new UpdateHallCommand(
            hall.TenantId, hall.Id, hall.Name, hall.Capacity, equipment, photoUrl, disciplinesWelcomed);
    }

    private static string FillIfMissing(string? current, string seeded)
        => string.IsNullOrWhiteSpace(current) ? seeded : current;

    /// <summary>
    /// The legacy-telephone-CTA top-up — <c>null</c> when the page has no such block. #4680: a page
    /// composed before #4593 shipped was skipped by <c>ApplyTenantPagesAsync</c>'s slug guard on every
    /// boot since, so its literal <c>tel:</c> CTA never upgraded to the fact form. Patches ONLY a Cta
    /// block whose href is that literal scheme — the one shape INV-CONTENT-004 now forbids outright
    /// (<c>CtaPayload.Literal</c> throws on it), so it can never be an owner's current, intentional edit.
    /// Every other block, including whatever the owner has since edited in /admin, is returned unchanged.
    /// A page composed after #4593 already uses the fact form and has no such block, so this is a no-op.
    /// </summary>
    internal static IReadOnlyList<ContentBlockRequest>? LegacyTelephoneCtaTopUpFor(ContentPageDto page)
    {
        if (!page.Blocks.Any(IsLegacyTelephoneLiteralCta))
            return null;

        return page.Blocks
            .Select(b => IsLegacyTelephoneLiteralCta(b) ? b with { CtaUrl = null, CtaTenantFact = TenantFact.Telephone } : b)
            .Select(ToContentBlockRequest)
            .ToList();
    }

    private static bool IsLegacyTelephoneLiteralCta(ContentBlockDto block) =>
        block.BlockType == "Cta" && block.CtaTenantFact is null
        && block.CtaUrl is { } url && url.StartsWith("tel:", StringComparison.OrdinalIgnoreCase);

    private static ContentBlockRequest ToContentBlockRequest(ContentBlockDto b) => new(
        b.BlockType, b.Order, b.HeadingText, b.HeadingLevel, b.Markdown,
        b.CtaLabel, b.CtaUrl, b.CtaTenantFact, b.EmbedUrl, b.EmbedCaption,
        b.ImageMediaRef, b.ImageAltText, b.ImageCaption,
        b.GalleryItems?.Select(g => new GalleryItemRequest(g.MediaRef, g.AltText, g.Caption)).ToList());

    /// <summary>One publishable page: its address, its title, and the blocks it is made of.</summary>
    internal sealed record PageDefinition(string Slug, string Title, IReadOnlyList<ContentBlockRequest> Blocks);

    /// <summary>
    /// The TENANT-owned pages, served at <c>/pages/syntez/{slug}</c>. Read off staging 2026-08-23.
    /// </summary>
    internal static IReadOnlyList<PageDefinition> TenantPages { get; } =
    [
        new("pro-prostir", "Про простір «Синтез Йога»",
        [
            Heading(1, "Простір «Синтез Йога»", level: 1),
            RichText(2,
                "«Синтез Йога» — простір комплексного відновлення у Подільському районі Києва "
              + "(вул. Юрківська, 28), за 5 хвилин від метро.\n\n"
              + "Ми поєднуємо групові заняття з йоги та тілесних практик, звукові медитації, дихальні "
              + "техніки й тематичні майстер-класи в одному безпечному просторі — щоб не збирати послуги "
              + "по різних місцях, а отримувати системну підтримку там, де комфортно."),
            Heading(3, "Наш підхід", level: 3),
            RichText(4,
                "Заняття будуються на поєднанні професійного викладання йоги з медичними знаннями в "
              + "галузі анатомії, фізіології та біомеханіки — безпечно, обґрунтовано і з увагою до "
              + "індивідуальних особливостей кожного учасника. Невеликі групи дозволяють приділяти "
              + "достатньо уваги кожній людині."),
            Heading(5, "Абонементи", level: 3),
            RichText(6,
                "Познайомитися з простором можна на пробному занятті за 300 грн. Далі — абонементи на "
              + "4, 8 або 12 занять: що більше відвідувань, то нижча вартість одного заняття."),
            Heading(7, "У просторі", level: 3),
            RichText(8,
                "У просторі є все необхідне для комфортної практики: професійні килимки, блоки, ремені "
              + "та інший допоміжний інвентар. Для медитацій і завершення занять використовуються дів'я, "
              + "співоча чаша та дзвіночки, що допомагають створити атмосферу спокою, присутності та "
              + "глибшого занурення в практику. 12 — максимальна кількість відвідувачів для групових занять."),
            CtaAddressingFact(9, "Подивитися розклад", TenantFact.ScheduleUrl),
        ]),
        new("pershyi-vizyt", "Перший візит",
        [
            Heading(1, "Якщо ви йдете вперше", level: 1),
            RichText(2,
                "Пробне заняття коштує 300 грн — щоб познайомитися з простором і зрозуміти, чи вам підходить.\n\n"
              + "Із собою нічого спеціального брати не потрібно — у студії є професійні килимки, блоки, "
              + "ремені та інший інвентар для практики. Вдягніться зручно — у чому вам комфортно рухатися. "
              + "Приходьте за 10–15 хвилин до початку, щоб спокійно переодягнутися і влаштуватися.\n\n"
              + "Якщо ви ніколи не займалися — це нормально і про це варто сказати перед заняттям. "
              + "Практику адаптують."),
            Heading(3, "Як оплатити", level: 3),
            RichText(4, "Оплата на місці. Онлайн-оплата запрацює разом із записом."),
            // #4590/#4593 — addresses the tenant's own phone, resolved at render time, instead of
            // storing a literal that can drift from what the owner edits in /admin/settings.
            CtaAddressingFact(5, "Зателефонувати", TenantFact.Telephone),
            Cta(6, "Написати в Instagram", "https://www.instagram.com/syntez.yoga"),
        ]),
        new("tsiny", "Ціни",
        [
            Heading(1, "Ціни", level: 1),
            RichText(2,
                "Пробне заняття — 300 грн. Щоб познайомитися з простором і зрозуміти, чи вам підходить.\n\n"
              + "Разове групове заняття — 500 грн.\nІндивідуальне заняття — 1 200 грн.\n\n"
              + "Абонементи:\n4 заняття — 1 900 грн (475 грн за заняття)\n"
              + "8 занять — 3 600 грн (450 грн за заняття)\n"
              + "12 занять — 4 800 грн (400 грн за заняття)\n\n"
              + "Що більше занять в абонементі, то дешевше коштує одне."),
            RichText(3, "Оплата та оформлення абонемента — у студії. Онлайн-оплата запрацює разом із записом."),
            // #4593 — addresses the tenant's current slug at render time, so this CTA cannot repeat the
            // legacy-slug drift a comment here used to warn about (a hand-typed /s/sintez/classes that
            // only kept working via PublicSurfaceExistenceMiddleware's redirect).
            CtaAddressingFact(4, "Розклад", TenantFact.ScheduleUrl),
        ]),
    ];

    /// <summary>
    /// The founder's ACTOR-owned page, served at <c>/p/{actor-slug}/pages/{slug}</c>. It belongs to the
    /// person, not the studio: it travels with her if she ever teaches somewhere else.
    /// </summary>
    internal static PageDefinition FounderPage { get; } =
        new("pro-zasnovnytsyu", "Про засновницю",
        [
            Heading(1, HostName, level: 1),
            RichText(2,
                "Лікар-кардіолог з понад 10-річним клінічним досвідом та сертифікований викладач йоги "
              + "(RYT 100)."),
            Heading(3, "Медична освіта", level: 3),
            RichText(4,
                "Ужгородський національний університет, медичний факультет, спеціальність «Лікувальна "
              + "справа» (2004–2010). Інтернатура за спеціальністю «Внутрішні хвороби», Інститут "
              + "геронтології ім. Д.Ф. Чеботарьова НМАПО імені П.Л. Шупика (2010–2012). Професійна "
              + "підготовка за спеціальністю «Кардіологія», Інститут кардіології ім. М.Д. Стражеска "
              + "НМАПО імені П.Л. Шупика (2012)."),
            Heading(5, "Клінічний досвід", level: 3),
            RichText(6,
                "З 2012 року працювала лікарем-кардіологом і терапевтом: у Клінічній лікарні №15 "
              + "Подільського району м. Києва (2012–2019), медичному центрі K.Medical Group (2012–2015) "
              + "та медичному центрі «Медельвейс» (2020–2024)."),
            Heading(7, "Йога", level: 3),
            RichText(8,
                "Особисту практику розпочала у 2018 році. Протягом 2018–2020 років навчалася у школі "
              + "йоги Тетяни Кунянської — принципи класичної йоги, безпечна побудова практики, робота з "
              + "тілом. У 2024 році закінчила курс підготовки викладачів йоги у школі «Sense» Олени "
              + "Бакай (міжнародна сертифікація RYT 100), у 2025 — семінар «Біомеханіка асан у йозі» "
              + "(ISHVARA YOGA). Викладала у студії YogaLifeStyle (2024), з серпня 2024 року — у "
              + "просторі Vseredyni.\n\n"
              + "Поєднання медичної освіти, багаторічного клінічного досвіду та підготовки викладача "
              + "йоги дозволяє будувати заняття на основі анатомії, фізіології та біомеханіки — безпечно "
              + "і з увагою до кожної людини."),
            // Deliberately still a literal, unlike the tenant pages' schedule CTAs above: this page is
            // ACTOR-owned (no Tenant), and TenantFact resolution has nothing to resolve against here —
            // see DEC-100's open question on platform-scoped pages. It drifts the same way the tenant
            // pages used to if the slug ever changes; not fixed here, out of this task's scope.
            Cta(9, "Подивитися заняття", ClassesUrl),
        ]);

    private const string ClassesUrl = $"/s/{Slug}/classes";

    private static ContentBlockRequest Heading(int order, string text, int level) =>
        new("Heading", order, text, level, null, null, null, null, null, null, null, null, null, null);

    private static ContentBlockRequest RichText(int order, string markdown) =>
        new("RichText", order, null, null, markdown, null, null, null, null, null, null, null, null, null);

    private static ContentBlockRequest Cta(int order, string label, string url) =>
        new("Cta", order, null, null, null, label, url, null, null, null, null, null, null, null);

    private static ContentBlockRequest CtaAddressingFact(int order, string label, TenantFact fact) =>
        new("Cta", order, null, null, null, label, null, fact, null, null, null, null, null, null);
}
