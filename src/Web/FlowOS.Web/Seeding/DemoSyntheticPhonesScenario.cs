// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Seeding;

// #6801 — confirms the phone of every account that carries a SYNTHETIC number. #5135 made the phone the
// account key and #5137 holds an account whose phone is unconfirmed on the security settings until the number
// is bound through the platform bot; a seeded +999… number cannot be bound by anyone, so on a stand with the
// bot configured (staging) no seeded account could pass the gate. New accounts are now created confirmed
// (DemoPeople); this reaches the ones that already exist — including those the older demo scenarios made.
//
// Scoped by the number, not by the email domain: the +999 country code is unassigned in E.164 (SeedPhones),
// so a number in that range names no person and asserting it confirmed claims nothing about anybody. An
// account with a real number is never touched. Runs last, after every scenario that creates accounts, and
// is safe on every boot.
internal sealed class DemoSyntheticPhonesScenario : ISeedScenario
{
    public string Name => "demo-synthetic-phones";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();
        var unconfirmed = await userManager.Users
            .Where(u => u.PhoneNumber != null && u.PhoneNumber.StartsWith(SeedPhones.SyntheticPrefix) && !u.PhoneNumberConfirmed)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        foreach (var user in unconfirmed)
        {
            user.PhoneNumberConfirmed = SeedPhones.IsSynthetic(user.PhoneNumber);
            var result = await userManager.UpdateAsync(user).ConfigureAwait(false);
            if (!result.Succeeded)
                throw new InvalidOperationException(
                    $"Demo seed failed (confirm synthetic phone {user.Email}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
        }

        services.GetRequiredService<ILoggerFactory>().CreateLogger<DemoSyntheticPhonesScenario>()
            .LogInformation("Confirmed the phone of {Count} account(s) carrying a synthetic number.", unconfirmed.Count);
    }
}
