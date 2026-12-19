// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Studios;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// FlowOS#11048, layer 4 (D4a) — the stand state «student-membership-ending»: no scenario seeded a membership that is about to end (verification-stand-memberships has active, unlimited, paused and
// lapsed). Two students of one studio, each with an account and a CRM client linked to it, each one step from the end: one has a single visit left, the other has days left and plenty of visits.
// The dates are offsets from the clock the seed runs on (SeedClock, TIME-003), so the state is «ending» on the day it is made, never on a literal date.
//
// Idempotent: skips when its studio exists, like every demo scenario.
internal sealed class DemoStudentMembershipEndingScenario : ISeedScenario
{
    internal const string TenantSlug = "demo-ending";
    public const string HostEmail = "ending.host@demo.flowos.ua";
    public const string FewVisitsStudentEmail = "ending.student.visits@demo.flowos.ua";
    public const string FewDaysStudentEmail = "ending.student.days@demo.flowos.ua";
    public const string DemoPassword = "Demo!Ending#2026";

    // Days left on the membership that ends by the calendar; the other one ends by its visits.
    internal const int DaysLeft = 3;

    public string Name => "demo-student-membership-ending";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenantRepository = services.GetRequiredService<ITenantRepository>();
        if (await tenantRepository.FindBySlugAsync(TenantSlug, cancellationToken).ConfigureAwait(false) is not null)
            return;

        var tenantId = TenantId.New();
        await StudioProvisioning.CreateStudioAsync(
            services, tenantId, "Demo — Абонемент добігає кінця", TenantSlug, cancellationToken).ConfigureAwait(false);

        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();
        var roleManager = services.GetRequiredService<RoleManager<FlowOSRole>>();

        var host = FlowOSUser.CreateTenantUser(SeedPhones.For(HostEmail), tenantId, HostEmail);
        host.EmailConfirmed = true;
        host.PhoneNumberConfirmed = SeedPhones.IsSynthetic(host.PhoneNumber);
        ThrowIfFailed(await userManager.CreateAsync(host, DemoPassword).ConfigureAwait(false), "ending host");
        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Host))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Host)).ConfigureAwait(false);
        await userManager.AddToRoleAsync(host, FlowOSRoles.Host).ConfigureAwait(false);

        var now = SeedClock.Now(services);
        var resolveClient = services.GetRequiredService<ResolveOrCreateLinkedClientHandler>();
        var createMembership = services.GetRequiredService<CreateMembershipHandler>();

        async Task<MembershipClientId> StudentAsync(string email)
        {
            var student = FlowOSUser.CreatePlatformUser(SeedPhones.For(email), email);
            student.EmailConfirmed = true;
            student.PhoneNumberConfirmed = SeedPhones.IsSynthetic(student.PhoneNumber);
            ThrowIfFailed(await userManager.CreateAsync(student, DemoPassword).ConfigureAwait(false), email);
            var clientId = await resolveClient
                .HandleAsync(new ResolveOrCreateLinkedClientCommand(tenantId, new PlatformActorId(student.Id), email), cancellationToken)
                .ConfigureAwait(false);
            return new MembershipClientId(clientId.Value);
        }

        // One visit left of a plan of one: the end comes with the next class, long before the date.
        await createMembership.HandleAsync(new CreateMembershipCommand(
                tenantId, await StudentAsync(FewVisitsStudentEmail).ConfigureAwait(false), "Абонемент на 1 заняття", Visits: 1,
                now.AddDays(-20), now.AddDays(40)), cancellationToken)
            .ConfigureAwait(false);

        // Days left of a plan of eight: the end comes with the calendar, with every visit still unused.
        await createMembership.HandleAsync(new CreateMembershipCommand(
                tenantId, await StudentAsync(FewDaysStudentEmail).ConfigureAwait(false), "Абонемент на 8 занять", Visits: 8,
                now.AddDays(-27), now.AddDays(DaysLeft)), cancellationToken)
            .ConfigureAwait(false);
    }

    private static void ThrowIfFailed(IdentityResult result, string label)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Demo seed failed ({label}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
