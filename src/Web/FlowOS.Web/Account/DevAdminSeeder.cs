// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;

using FlowOS.Web.Seeding;

namespace FlowOS.Web.Account;

// Development-only convenience: guarantees a Host account exists so the
// role-gated /admin/* area is reachable before real role assignment is built.
// Never invoked outside Development/Container — see Program.cs.
public static class DevAdminSeeder
{
    public static async Task SeedHostAsync(IServiceProvider services, IConfiguration configuration)
    {
        var email = configuration["DevSeed:StudioOwner:Email"] ?? "dev-owner@flowos.local";
        var password = configuration["DevSeed:StudioOwner:Password"] ?? "DevOwner!2026";

        var roleManager = services.GetRequiredService<RoleManager<FlowOSRole>>();
        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();

        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Host))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Host));

        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            user = FlowOSUser.CreatePlatformUser(SeedPhones.For(email), email);
            user.EmailConfirmed = true;
            var created = await userManager.CreateAsync(user, password);
            if (!created.Succeeded)
                throw new InvalidOperationException(
                    $"Dev Host seed failed: {string.Join("; ", created.Errors.Select(e => e.Description))}");
        }

        if (!await userManager.IsInRoleAsync(user, FlowOSRoles.Host))
            await userManager.AddToRoleAsync(user, FlowOSRoles.Host);
    }
}
