// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Studios;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// FlowOS#11048, layer 4 (D8) — the first prod-like stand state, «host-prod-like-non-teaching-owner». Bugs found on prod did not reproduce on staging because staging data was years of manual checks, not the
// shape prod has. #11044 is the first: the client card of a studio hides the phone of a student with an account. What that shape needs, and a seeded studio never had: an owner who does NOT teach (role Host only,
// no practitioner profile), students whose accounts were made before DEC-391 (some with a phone, some with none), and CRM records that were made before the fix of #11044 — linked to the account, with no phone
// on the record. «Every divergence found from prod becomes a state»: this is the first one, and the next is added beside it.
//
// Three students, one for each way the record and the account can stand to each other:
//   · a phone on the account, none on the record  — the #11044 case: the next booking must hand the account's phone to the record;
//   · no phone anywhere (the pre-DEC-391 account)  — nothing to hand over, the record stays as it is;
//   · a phone typed by the studio, another on the account — the studio's own number is never overwritten.
// The accounts are made like every seeded account (a synthetic key, SeedPhones); the state does not confirm a number, the cross-cutting demo-synthetic-phones scenario does for every seeded account.
// Idempotent: skips when its studio exists.
internal sealed class DemoHostProdLikeScenario : ISeedScenario
{
    internal const string TenantSlug = "demo-prodlike";
    public const string HostEmail = "prodlike.host@demo.flowos.ua";
    public const string AccountPhoneStudentEmail = "prodlike.student.account-phone@demo.flowos.ua";
    public const string NoPhoneStudentEmail = "prodlike.student.no-phone@demo.flowos.ua";
    public const string StudioPhoneStudentEmail = "prodlike.student.studio-phone@demo.flowos.ua";
    public const string DemoPassword = "Demo!ProdLike#2026";

    // The number the studio typed for its own record of the third student: a real-looking national number, never the account's.
    internal const string StudioTypedPhone = "+380501234567";

    public string Name => "demo-host-prod-like";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenantRepository = services.GetRequiredService<ITenantRepository>();
        if (await tenantRepository.FindBySlugAsync(TenantSlug, cancellationToken).ConfigureAwait(false) is not null)
            return;

        var tenantId = TenantId.New();
        await StudioProvisioning.CreateStudioAsync(
            services, tenantId, "Demo — Власник, що не веде заняття", TenantSlug, cancellationToken).ConfigureAwait(false);

        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();
        var roleManager = services.GetRequiredService<RoleManager<FlowOSRole>>();

        // The owner does not teach: the Host role and nothing else, and no practitioner profile.
        var host = FlowOSUser.CreateTenantUser(SeedPhones.For(HostEmail), tenantId, HostEmail);
        host.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(host, DemoPassword).ConfigureAwait(false), "prod-like host");
        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Host))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Host)).ConfigureAwait(false);
        await userManager.AddToRoleAsync(host, FlowOSRoles.Host).ConfigureAwait(false);

        var resolve = services.GetRequiredService<ResolveOrCreateLinkedClientHandler>();

        async Task<FlowOSUser> AccountAsync(string email)
        {
            var user = FlowOSUser.CreatePlatformUser(SeedPhones.For(email), email);
            user.EmailConfirmed = true;
            ThrowIfFailed(await userManager.CreateAsync(user, DemoPassword).ConfigureAwait(false), email);
            return user;
        }

        // The record as it was made before the fix of #11044: linked to the account, no phone on it.
        var withAccountPhone = await AccountAsync(AccountPhoneStudentEmail).ConfigureAwait(false);
        await resolve.HandleAsync(new ResolveOrCreateLinkedClientCommand(tenantId, new PlatformActorId(withAccountPhone.Id), AccountPhoneStudentEmail), cancellationToken)
            .ConfigureAwait(false);

        // The account of before DEC-391: no phone at all (the number given up the way «Це не я» does, DEC-365).
        var withoutPhone = await AccountAsync(NoPhoneStudentEmail).ConfigureAwait(false);
        withoutPhone.ReleaseClaimedPhone(SeedPhones.For(NoPhoneStudentEmail));
        ThrowIfFailed(await userManager.UpdateAsync(withoutPhone).ConfigureAwait(false), "prod-like student without a phone");
        await resolve.HandleAsync(new ResolveOrCreateLinkedClientCommand(tenantId, new PlatformActorId(withoutPhone.Id), NoPhoneStudentEmail), cancellationToken)
            .ConfigureAwait(false);

        // A record the studio typed, with its own number, that the person's account then links to by e-mail.
        var withStudioPhone = await AccountAsync(StudioPhoneStudentEmail).ConfigureAwait(false);
        await services.GetRequiredService<CreateClientHandler>()
            .HandleAsync(new CreateClientCommand(tenantId, "Студійна", "Адреса", StudioPhoneStudentEmail, StudioTypedPhone, GdprConsentGiven: true), cancellationToken)
            .ConfigureAwait(false);
        await resolve.HandleAsync(new ResolveOrCreateLinkedClientCommand(tenantId, new PlatformActorId(withStudioPhone.Id), StudioPhoneStudentEmail), cancellationToken)
            .ConfigureAwait(false);
    }

    private static void ThrowIfFailed(IdentityResult result, string label)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Demo seed failed ({label}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
