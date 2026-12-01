// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Studios;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// #10134 — the public schedule of the verification stand. The tenant `vstand` carried no class, so /s/vstand/classes showed
// its empty state only and a measurement of the date heads, the rows, the first-class chip, the JSON-LD list and the dark theme
// of that page found nothing to measure (#10124, #10107 on staging, 2026-11-11).
//
// Same marker as the rest of the stand (the slug `vstand`), so a reset of the state stand-verification archives these classes with the tenant.
// Re-runnable and self-refreshing: each offset is filled only if no slot starts at that instant, the way demo-bookable-stand tops
// itself up, so the stand does not age out. It does nothing for any tenant other than `vstand` and nothing when `vstand` is absent.
internal sealed class VerificationStandClassesScenario : ISeedScenario
{
    private const string Discipline = "Hatha";
    private const int Capacity = 10;
    private const int StartHourLocal = 18;
    private const long TrialPriceKopecks = 15_000;

    // Whole days ahead of today (studio time): spread over more than a week, so the week and the month both hold some, with
    // two prices and one class that is free.
    private static readonly (int DayOffset, string Title, long? PriceKopecks)[] Classes =
    [
        (1, "Ранкова хатха · перевірка", 30_000),
        (2, "Інь-йога · перевірка", 35_000),
        (3, "Віньяса · перевірка", null),
        (5, "Мобільність · перевірка", 30_000),
        (9, "Хатха для початківців · перевірка", 25_000),
    ];

    public string Name => "verification-stand-classes";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenant = await services.GetRequiredService<ITenantRepository>()
            .FindBySlugAsync(VerificationStandScenario.Slug, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
            return;

        var tenantId = new TenantId(tenant.Id.Value);
        var studioTime = services.GetRequiredService<StudioTime>();
        var slots = services.GetRequiredService<IScheduleSlotRepository>();
        var create = services.GetRequiredService<CreateScheduleSlotHandler>();
        var openBooking = services.GetRequiredService<OpenSlotForBookingHandler>();

        // `SetTrialClassPolicyHandler` upserts, so the first-class chip is on after every run.
        await services.GetRequiredService<SetTrialClassPolicyHandler>()
            .HandleAsync(new SetTrialClassPolicyCommand(tenantId, Enabled: true, TrialPricingMode.Discounted, TrialPriceKopecks), cancellationToken)
            .ConfigureAwait(false);

        // A class without an instructor is filtered out of the feeds, so read the roster the stand's host is on.
        var instructorId = (await services.GetRequiredService<IStudioInstructorRepository>()
            .GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false))
            .Select(i => (StudioInstructorId?)i.Id)
            .FirstOrDefault();

        var today = studioTime.Today;
        foreach (var (dayOffset, title, price) in Classes)
        {
            var startUtc = studioTime.StartOfDay(today.AddDays(dayOffset)).AddHours(StartHourLocal);
            var existing = await slots.GetInWindowAsync(tenantId, startUtc, startUtc.AddMinutes(1), cancellationToken).ConfigureAwait(false);
            if (existing.Count > 0)
                continue;

            var slot = await create.HandleAsync(
                new CreateScheduleSlotCommand(
                    tenantId, title, startUtc, startUtc.AddHours(1), Capacity, Discipline,
                    InstructorId: instructorId, PriceKopecks: price),
                cancellationToken).ConfigureAwait(false);

            await openBooking.HandleAsync(new OpenSlotForBookingCommand(tenantId, new ScheduleSlotId(slot.Id)), cancellationToken)
                .ConfigureAwait(false);
        }
    }
}
