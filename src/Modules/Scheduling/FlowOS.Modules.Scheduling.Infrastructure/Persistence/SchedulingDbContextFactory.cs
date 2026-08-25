// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence;

// Design-time factory so `dotnet ef migrations` can construct the context without the Web startup project —
// the same pattern every other module already has (Payments/Booking/Platform/…). The connection string is
// used only to instantiate the context for model inspection; migrations are generated from OnModelCreating,
// not the DB. Scheduling was missing this file (#4403) — `dev.ps1 migration -Module Scheduling` failed
// with "Unable to resolve service for type DbContextOptions<SchedulingDbContext>" until this was added.
internal sealed class SchedulingDbContextFactory : IDesignTimeDbContextFactory<SchedulingDbContext>
{
    public SchedulingDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<SchedulingDbContext>()
            .UseNpgsql("Host=localhost;Database=flowos_platform;Username=flowos;Password=flowos_dev")
            .Options;

        return new SchedulingDbContext(options);
    }
}
