// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Media;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Studios;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Seeding;

// A STAGING COPY OF THE «СИНТЕЗ» PAGE FOR SCREEN TAKES (flowos-marketing#234, step 2).
//
// The recordings of a studio's own ad are made on staging, never on production, and never on the reference
// studio of #2819 either: that one is the studio of truth (#3356) and carries no seeded schedule on purpose.
// So this is a second tenant that LOOKS like it — the same name, the same street (read from the same
// `Studios:ReferenceTenant` configuration, so it cannot drift from the reference studio and is not written in
// this repository) — with what a recording needs and the reference studio refuses to have: a week of classes
// in the four directions the page names, the first class at 300 ₴, and the public «Шукаю» form.
//
// WHAT IS INVENTED, and must stay so: the three teachers are names that belong to nobody, they are roster rows
// only (no account, no photo, no public profile), the hall has no photo, and no phone is set. The prices other
// than the first class are demo values, not the studio's price list.
//
// Identity (tenant, host, roster) is create-once. The schedule is topped up on EVERY run, one class per
// (day, hour) that has none, never moved or removed — so a re-seed between two recordings changes nothing the
// recording stands on, and the stand does not age (the rule of #3667).
internal sealed class DemoSyntezAdScenario : ISeedScenario
{
    internal const string TenantSlug = "syntez-ad";
    internal const string HostEmail = "syntez-ad.host@demo.flowos.ua";

    // The first class, as the public page names it («Перше заняття — 300 ₴»). 300 ₴ in kopecks.
    internal const long FirstClassPriceKopecks = 30_000;

    // A demo value: the studio's real price list lives in configuration and is not copied here.
    internal const long ClassPriceKopecks = 40_000;

    internal const string HostName = "Ірина Левчук";
    internal static readonly string[] OtherInstructorNames = ["Назар Кравчук", "Марта Гнатюк"];

    // The four directions the ad names: «Хатха, пілатес, стретчинг і йога». Every name must exist in the discipline taxonomy, or
    // SetDisciplinesWelcomedHandler drops it silently.
    internal static readonly string[] Disciplines = ["Hatha", "Pilates", "Stretch", "Vinyasa"];

    internal const int DaysAhead = 7;

    internal readonly record struct ClassTemplate(DayOfWeek Day, int Hour, int Minute, string Title, string Discipline, int Capacity);

    internal static readonly ClassTemplate[] Week =
    [
        new(DayOfWeek.Monday, 8, 30, "Хатха-йога", "Hatha", 12),
        new(DayOfWeek.Monday, 19, 0, "Mat Pilates", "Pilates", 8),
        new(DayOfWeek.Tuesday, 19, 0, "Стретчинг", "Stretch", 12),
        new(DayOfWeek.Wednesday, 8, 30, "Хатха-йога", "Hatha", 12),
        new(DayOfWeek.Wednesday, 19, 0, "Mat Pilates", "Pilates", 8),
        new(DayOfWeek.Thursday, 19, 0, "Хатха-йога для початківців", "Hatha", 12),
        new(DayOfWeek.Friday, 10, 0, "Mat Pilates", "Pilates", 8),
        new(DayOfWeek.Saturday, 11, 0, "Хатха-йога", "Hatha", 12),
        new(DayOfWeek.Sunday, 11, 0, "Стретчинг", "Stretch", 12),
    ];

    public string Name => "demo-syntez-ad";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenants = services.GetRequiredService<ITenantRepository>();
        var tenant = await tenants.FindBySlugAsync(TenantSlug, cancellationToken).ConfigureAwait(false);

        var tenantId = tenant is null
            ? await ProvisionAsync(services, tenants, cancellationToken).ConfigureAwait(false)
            : new TenantId(tenant.Id.Value);

        await TopUpTrialPolicyAsync(services, tenantId, cancellationToken).ConfigureAwait(false);
        await TopUpScheduleAsync(services, tenantId, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<TenantId> ProvisionAsync(
        IServiceProvider services, ITenantRepository tenants, CancellationToken cancellationToken)
    {
        var facts = services.GetRequiredService<IOptions<ReferenceTenantOptions>>().Value;
        var street = ReferenceTenantOptions.Required(facts.StreetAddress, "StreetAddress");

        var tenantId = TenantId.New();
        await StudioProvisioning.CreateStudioAsync(
            services, tenantId, SyntezStudioFacts.TenantName, TenantSlug, cancellationToken, Disciplines).ConfigureAwait(false);

        await services.GetRequiredService<UpdateStudioSettingsHandler>()
            .HandleAsync(new UpdateStudioSettingsCommand(
                tenantId, Actor: "seed", StreetAddress: street, AddressLocality: SyntezStudioFacts.AddressLocality,
                Telephone: null, GoogleBusinessProfileUrl: null, TimeZoneId: SyntezStudioFacts.TimeZoneId,
                Coordinates: null), cancellationToken).ConfigureAwait(false);

        if (SeedImages.Read(SeedImages.SyntezLogo) is { } logo)
        {
            var logoRef = await services.GetRequiredService<MediaUploadService>()
                .UploadAsync(logo, MediaScope.ForPublicTenant(tenantId), cancellationToken).ConfigureAwait(false);
            await services.GetRequiredService<SetTenantLogoHandler>()
                .HandleAsync(new SetTenantLogoCommand(tenantId, logoRef.Key), cancellationToken).ConfigureAwait(false);
        }

        await DemoPeople.CreatePractitionerAsync(
            services, HostEmail, HostName, ["Hatha"], tenantId, avatarFile: null, galleryFiles: [], cancellationToken).ConfigureAwait(false);
        await DemoPeople.EnsureHostOnRosterAsync(services, tenantId, HostEmail, avatarFile: null, cancellationToken).ConfigureAwait(false);

        var createInstructor = services.GetRequiredService<CreateStudioInstructorHandler>();
        foreach (var name in OtherInstructorNames)
            await createInstructor.HandleAsync(new CreateStudioInstructorCommand(tenantId, name), cancellationToken).ConfigureAwait(false);

        return tenantId;
    }

    // Unconditional: the first class at 300 ₴ is what the page's «Перше заняття — 300 ₴» line and the booking sheet read, and the handler upserts.
    private static Task TopUpTrialPolicyAsync(IServiceProvider services, TenantId tenantId, CancellationToken cancellationToken)
        => services.GetRequiredService<SetTrialClassPolicyHandler>()
            .HandleAsync(new SetTrialClassPolicyCommand(tenantId, Enabled: true, TrialPricingMode.Discounted, FirstClassPriceKopecks), cancellationToken);

    private static async Task TopUpScheduleAsync(IServiceProvider services, TenantId tenantId, CancellationToken cancellationToken)
    {
        var studioTime = services.GetRequiredService<StudioTime>();
        var slots = services.GetRequiredService<IScheduleSlotRepository>();
        var create = services.GetRequiredService<CreateScheduleSlotHandler>();
        var open = services.GetRequiredService<OpenSlotForBookingHandler>();
        var now = SeedClock.Now(services);
        var today = studioTime.Today;

        var instructors = await services.GetRequiredService<IStudioInstructorRepository>()
            .GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var byName = instructors.ToDictionary(i => i.DisplayName, i => i.Id, StringComparer.Ordinal);

        for (var offset = 0; offset <= DaysAhead; offset++)
        {
            var day = today.AddDays(offset);
            foreach (var template in Week.Where(t => t.Day == day.DayOfWeek))
            {
                var startUtc = studioTime.StartOfDay(day).AddHours(template.Hour).AddMinutes(template.Minute);
                if (startUtc <= now.AddHours(1))
                    continue;

                var existing = await slots.GetInWindowAsync(tenantId, startUtc, startUtc.AddMinutes(1), cancellationToken).ConfigureAwait(false);
                if (existing.Count > 0)
                    continue;

                var teacher = template.Discipline switch
                {
                    "Hatha" => HostName,
                    "Pilates" => OtherInstructorNames[0],
                    _ => OtherInstructorNames[1],
                };

                var slot = await create.HandleAsync(new CreateScheduleSlotCommand(
                        tenantId, template.Title, startUtc, startUtc.AddHours(1), template.Capacity, template.Discipline,
                        InstructorId: byName.TryGetValue(teacher, out var id) ? id : null,
                        PriceKopecks: ClassPriceKopecks),
                    cancellationToken).ConfigureAwait(false);

                await open.HandleAsync(new OpenSlotForBookingCommand(tenantId, new ScheduleSlotId(slot.Id)), cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
