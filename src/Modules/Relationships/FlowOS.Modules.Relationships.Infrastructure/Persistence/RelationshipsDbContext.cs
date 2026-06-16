using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence;

// Platform-scoped context — no TenantId global filter.
// StudentProfile implements IPlatformOwned (no TenantId).
public sealed class RelationshipsDbContext : DbContext
{
    public RelationshipsDbContext(DbContextOptions<RelationshipsDbContext> options) : base(options) { }

    public DbSet<StudentProfile> StudentProfiles => Set<StudentProfile>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfiguration(new StudentProfileConfiguration());
    }
}
