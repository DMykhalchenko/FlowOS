// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence;

internal sealed class RelationshipsDbContextFactory : IDesignTimeDbContextFactory<RelationshipsDbContext>
{
    public RelationshipsDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<RelationshipsDbContext>()
            .UseNpgsql("Host=localhost;Database=flowos_platform;Username=flowos;Password=flowos_dev")
            .Options;

        return new RelationshipsDbContext(options);
    }
}
