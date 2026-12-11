// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Account;

/// <summary>
/// Grants <see cref="FlowOSRoles.PlatformAdmin"/> to the accounts named in configuration
/// (<c>Platform:Admins</c>), so the platform-admin surfaces have someone who can reach them without a
/// code change.
/// </summary>
/// <remarks>
/// <para><b>It grants, and never revokes.</b> Removing an address from configuration does not strip the
/// role. Revocation through a config file is a foot-gun with no audit trail: a typo, a environment that
/// loads a different appsettings, or a secret that fails to mount would silently demote every
/// administrator on the next boot — and the failure only shows up when somebody needs the access. Taking
/// the role away is a deliberate act, and belongs to a surface that records who did it.</para>
///
/// <para><b>An address that matches no account is not an error.</b> The configuration is written before
/// the person registers as often as after, so an unmatched entry is logged and skipped. Throwing would
/// mean a mistyped address takes down the boot for everyone.</para>
///
/// <para>Runs in every environment, unlike <see cref="DevAdminSeeder"/>: production is precisely where
/// the platform needs a reachable administrator.</para>
/// </remarks>
public static class PlatformAdminSeeder
{
    public const string ConfigurationKey = "Platform:Admins";

    public static async Task SeedAsync(IServiceProvider services, IConfiguration configuration, CancellationToken ct = default)
    {
        var logger = services.GetService<ILoggerFactory>()?.CreateLogger(typeof(PlatformAdminSeeder));

        try
        {
            await GrantAsync(services, configuration, logger, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Swallowed for the same reason as LegalDocumentSeeder, and because this one now runs BEFORE
            // any migration has necessarily been applied: an identity schema that is not there yet must
            // not stop the application from starting. It swallows a broken DI composition too, which is
            // a deliberate widening — the host must run for everyone else even when this one surface has
            // no administrator.
            //
            // Logged as an error, not a warning: "nobody can administer the platform" is a real outage of
            // this surface. This line is the ONLY evidence of it — an absence cannot be observed
            // (AGENTS.md → Evidence), so alert on this fixed message template rather than expecting
            // anyone to notice the missing grant. In the one case where the provider itself is broken
            // there is no logger either, and the failure is silent; that is the worst case and it is
            // named here because nothing else can name it.
            logger?.LogError(ex, "Platform administrators could not be seeded; no role was granted on this boot.");
        }
    }

    private static async Task GrantAsync(
        IServiceProvider services, IConfiguration configuration, ILogger? logger, CancellationToken ct)
    {
        var emails = configuration.GetSection(ConfigurationKey).Get<string[]>() ?? [];
        if (emails.Length == 0)
            return;

        var roleManager = services.GetRequiredService<RoleManager<FlowOSRole>>();
        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();

        if (!await roleManager.RoleExistsAsync(FlowOSRoles.PlatformAdmin).ConfigureAwait(false))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.PlatformAdmin)).ConfigureAwait(false);

        foreach (var email in emails.Where(e => !string.IsNullOrWhiteSpace(e)).Select(e => e.Trim()))
        {
            ct.ThrowIfCancellationRequested();

            var user = await userManager.FindByEmailAsync(email).ConfigureAwait(false);
            if (user is null)
            {
                logger?.LogWarning(
                    "{Key} names {Email}, which matches no account — the role will be granted on a later boot "
                    + "once that person registers.", ConfigurationKey, EmailMask.Mask(email));
                continue;
            }

            if (await userManager.IsInRoleAsync(user, FlowOSRoles.PlatformAdmin).ConfigureAwait(false))
                continue;

            var result = await userManager.AddToRoleAsync(user, FlowOSRoles.PlatformAdmin).ConfigureAwait(false);
            if (result.Succeeded)
                logger?.LogInformation("Granted {Role} to {Email}.", FlowOSRoles.PlatformAdmin, EmailMask.Mask(email));
            else
                logger?.LogError(
                    "Could not grant {Role} to {Email}: {Errors}", FlowOSRoles.PlatformAdmin, EmailMask.Mask(email),
                    string.Join("; ", result.Errors.Select(e => e.Description)));
        }
    }
}
