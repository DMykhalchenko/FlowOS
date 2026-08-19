// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FlowOS.Modules.LearningPaths.Infrastructure.Persistence;

internal sealed class LearningPathsDbContextFactory : IDesignTimeDbContextFactory<LearningPathsDbContext>
{
    public LearningPathsDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<LearningPathsDbContext>()
            .UseNpgsql("Host=localhost;Database=flowos_platform;Username=flowos;Password=flowos_dev")
            .Options;

        return new LearningPathsDbContext(options);
    }
}
