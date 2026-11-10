// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// #10061 — the membership half of the verification stand: one client of the vstand studio for each state
// a membership is shown in — active counted, active unlimited, suspended (the "paused" the sheet and the
// row keys of #7601 branch on), lapsed (read from ValidUntil, never stored, #8655) — and one client with
// no membership at all. Same marker as VerificationStandScenario: the slug and the e-mail domain.
//
// A scenario of its own rather than more lines in VerificationStandScenario, because that one is
// create-once on the tenant and staging already holds the tenant from layer 1: appended lines would
// never run there. This one skips on its own marker — a client with the active-counted address — and on
// a missing tenant (the stand scenario runs first in every profile).
internal sealed class VerificationStandMembershipsScenario : ISeedScenario
{
    public const string ActiveClientEmail = "vstand.member-active@" + VerificationStandScenario.EmailDomain;
    public const string UnlimitedClientEmail = "vstand.member-unlimited@" + VerificationStandScenario.EmailDomain;
    public const string SuspendedClientEmail = "vstand.member-suspended@" + VerificationStandScenario.EmailDomain;
    public const string LapsedClientEmail = "vstand.member-lapsed@" + VerificationStandScenario.EmailDomain;
    public const string NoMembershipClientEmail = "vstand.member-none@" + VerificationStandScenario.EmailDomain;

    public string Name => "verification-stand-memberships";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenant = await services.GetRequiredService<ITenantRepository>()
            .FindBySlugAsync(VerificationStandScenario.Slug, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
            return;

        var tenantId = new TenantId(tenant.Id.Value);
        var clients = services.GetRequiredService<IClientRepository>();
        if (await clients.FindByEmailAsync(tenantId, ActiveClientEmail, cancellationToken).ConfigureAwait(false) is not null)
            return;

        var now = (services.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow();
        var createClient = services.GetRequiredService<CreateClientHandler>();
        var createMembership = services.GetRequiredService<CreateMembershipHandler>();

        async Task<MembershipClientId> ClientAsync(string email, string firstName)
        {
            var client = await createClient
                .HandleAsync(new CreateClientCommand(tenantId, firstName, "Stand", email, Phone: null, GdprConsentGiven: true), cancellationToken)
                .ConfigureAwait(false);
            return new MembershipClientId(client.Id);
        }

        await createMembership.HandleAsync(new CreateMembershipCommand(
                tenantId, await ClientAsync(ActiveClientEmail, "Active"), "Абонемент на 8 занять", Visits: 8,
                now.AddDays(-10), now.AddDays(50)), cancellationToken)
            .ConfigureAwait(false);

        await createMembership.HandleAsync(new CreateMembershipCommand(
                tenantId, await ClientAsync(UnlimitedClientEmail, "Unlimited"), "Безліміт на місяць", Visits: 0,
                now.AddDays(-5), now.AddDays(25), IsUnlimited: true), cancellationToken)
            .ConfigureAwait(false);

        var suspended = await createMembership.HandleAsync(new CreateMembershipCommand(
                tenantId, await ClientAsync(SuspendedClientEmail, "Suspended"), "Абонемент на 8 занять", Visits: 8,
                now.AddDays(-10), now.AddDays(50)), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<SuspendMembershipHandler>()
            .HandleAsync(new SuspendMembershipCommand(tenantId, new MembershipId(suspended.Id), "client_request"), cancellationToken)
            .ConfigureAwait(false);

        await createMembership.HandleAsync(new CreateMembershipCommand(
                tenantId, await ClientAsync(LapsedClientEmail, "Lapsed"), "Абонемент на 8 занять", Visits: 8,
                now.AddDays(-60), now.AddDays(-10)), cancellationToken)
            .ConfigureAwait(false);

        await ClientAsync(NoMembershipClientEmail, "None").ConfigureAwait(false);
    }
}
