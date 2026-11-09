// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Platform.Application.Tenants;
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
// Create-once per studio by the presence of any terms row: a host who edited the rules is never overwritten on the next boot.
internal sealed class DemoHelpArticlesScenario : ISeedScenario
{
    private const string RulesStudioSlug = "demo-s7";
    private const string OfferingStudioSlug = "demo-collab";

    private const long HourPriceKopecks = 40000;
    private const long EveningPriceKopecks = 60000;
    private const int FreeCancelHours = 24;

    public string Name => "demo-help-articles";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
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
