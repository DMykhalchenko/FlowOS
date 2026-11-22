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

// FlowOS#11048, layer 4 (D4a) — the stand state «student-google-sign-in-without-a-phone»: the shape of the accounts that exist from before DEC-391, where Google proved the e-mail and nobody asked for a
// number. The account has a confirmed e-mail, a Google login (the provider identity Identity keeps) and NO phone: PhoneNumber is null and unconfirmed, as ReleaseClaimedPhone leaves it. It is a student
// of one studio, with a CRM client linked to the account, so the screens that read «the account's phone» (the host's client card, the booking gate) meet the account without one.
//
// A seed cannot sign in through Google, so the account also holds a password: the stand reaches it by e-mail and password, and the Google login is what makes the row the shape it is. Idempotent: skips
// when its studio exists.
internal sealed class DemoStudentGoogleNoPhoneScenario : ISeedScenario
{
    internal const string TenantSlug = "demo-google";
    public const string HostEmail = "google.host@demo.flowos.ua";
    public const string StudentEmail = "google.student@demo.flowos.ua";
    public const string DemoPassword = "Demo!Google#2026";

    // The provider's own key for the person; a fixed string so the row is the same on every seed.
    internal const string GoogleProviderKey = "stand-google-subject-student";

    public string Name => "demo-student-google-no-phone";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenantRepository = services.GetRequiredService<ITenantRepository>();
        if (await tenantRepository.FindBySlugAsync(TenantSlug, cancellationToken).ConfigureAwait(false) is not null)
            return;

        var tenantId = TenantId.New();
        await StudioProvisioning.CreateStudioAsync(
            services, tenantId, "Demo — Вхід через Google", TenantSlug, cancellationToken).ConfigureAwait(false);

        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();
        var roleManager = services.GetRequiredService<RoleManager<FlowOSRole>>();

        var host = FlowOSUser.CreateTenantUser(SeedPhones.For(HostEmail), tenantId, HostEmail);
        host.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(host, DemoPassword).ConfigureAwait(false), "google host");
        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Host))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Host)).ConfigureAwait(false);
        await userManager.AddToRoleAsync(host, FlowOSRoles.Host).ConfigureAwait(false);

        // Made like every platform account, then given up its number the way the profile's «Це не я» does (DEC-365): the key is gone and free, the account stays.
        var student = FlowOSUser.CreatePlatformUser(SeedPhones.For(StudentEmail), StudentEmail);
        student.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(student, DemoPassword).ConfigureAwait(false), "google student");
        ThrowIfFailed(
            await userManager.AddLoginAsync(student, new UserLoginInfo(Account.SocialAuthSchemes.Google, GoogleProviderKey, Account.SocialAuthSchemes.Google)).ConfigureAwait(false),
            "google login");
        student.ReleaseClaimedPhone(SeedPhones.For(StudentEmail));
        ThrowIfFailed(await userManager.UpdateAsync(student).ConfigureAwait(false), "google student without a phone");

        await services.GetRequiredService<ResolveOrCreateLinkedClientHandler>()
            .HandleAsync(new ResolveOrCreateLinkedClientCommand(tenantId, new PlatformActorId(student.Id), StudentEmail), cancellationToken)
            .ConfigureAwait(false);
    }

    private static void ThrowIfFailed(IdentityResult result, string label)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Demo seed failed ({label}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
