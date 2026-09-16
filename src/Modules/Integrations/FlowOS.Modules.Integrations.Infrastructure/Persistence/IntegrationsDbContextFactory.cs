// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FlowOS.Modules.Integrations.Infrastructure.Persistence;

// Design-time factory so `dotnet ef migrations` can construct the context without the Web startup project
// — the same pattern every other module already has (Payments/Booking/Platform/…). This one was missing
// (#3173 — found while generating this PR's own migration; `pwsh ./dev.ps1 migration -Module Integrations`
// failed with "Unable to resolve service for type DbContextOptions<IntegrationsDbContext>" until added).
// The connection string is used only to instantiate the context for model inspection; migrations are
// generated from OnModelCreating, not the DB.
internal sealed class IntegrationsDbContextFactory : IDesignTimeDbContextFactory<IntegrationsDbContext>
{
    public IntegrationsDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<IntegrationsDbContext>()
            .UseNpgsql("Host=localhost;Database=flowos_platform;Username=flowos;Password=flowos_dev")
            .Options;

        return new IntegrationsDbContext(options);
    }
}
