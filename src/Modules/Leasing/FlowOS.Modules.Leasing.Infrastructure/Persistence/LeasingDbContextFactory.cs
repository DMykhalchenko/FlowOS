// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FlowOS.Modules.Leasing.Infrastructure.Persistence;

// Design-time factory so `dotnet ef migrations` can construct the context without the Web startup
// project — the same pattern every other module has. The connection string only instantiates the
// context for model inspection; migrations are generated from OnModelCreating, not the database.
internal sealed class LeasingDbContextFactory : IDesignTimeDbContextFactory<LeasingDbContext>
{
    public LeasingDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<LeasingDbContext>()
            .UseNpgsql("Host=localhost;Database=flowos_platform;Username=flowos;Password=flowos_dev")
            .Options;

        return new LeasingDbContext(options);
    }
}
