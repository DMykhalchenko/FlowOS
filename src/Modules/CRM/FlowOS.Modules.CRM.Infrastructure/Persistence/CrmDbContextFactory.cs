// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FlowOS.Modules.CRM.Infrastructure.Persistence;

internal sealed class CrmDbContextFactory : IDesignTimeDbContextFactory<CrmDbContext>
{
    public CrmDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<CrmDbContext>()
            .UseNpgsql(
                "Host=localhost;Database=flowos_platform;Username=flowos;Password=flowos_dev",
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "crm"))
            .Options;

        return new CrmDbContext(options);
    }
}
