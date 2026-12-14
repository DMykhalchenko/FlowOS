// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FlowOS.Modules.DeveloperPlatform.Infrastructure.Persistence;

internal sealed class DeveloperPlatformDbContextFactory : IDesignTimeDbContextFactory<DeveloperPlatformDbContext>
{
    public DeveloperPlatformDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<DeveloperPlatformDbContext>()
            .UseNpgsql("Host=localhost;Database=flowos_platform;Username=flowos;Password=flowos_dev")
            .Options;

        return new DeveloperPlatformDbContext(options);
    }
}
