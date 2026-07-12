using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence;

// Platform-scoped context — no TenantId global filter.
// StudentProfile, TeacherStudentEdge implement IPlatformOwned. The student→teacher follow leg
// (StudentTeacherEdge) was retired in #2191 — follow converged onto FollowEdge.
public sealed class RelationshipsDbContext : DbContext
{
    public RelationshipsDbContext(DbContextOptions<RelationshipsDbContext> options) : base(options) { }

    public DbSet<StudentProfile> StudentProfiles => Set<StudentProfile>();
    public DbSet<TeacherStudentEdge> TeacherStudentEdges => Set<TeacherStudentEdge>();
    public DbSet<StudentStudioEdge> StudentStudioEdges => Set<StudentStudioEdge>();
    public DbSet<FollowEdge> FollowEdges => Set<FollowEdge>();
    public DbSet<FollowBlock> FollowBlocks => Set<FollowBlock>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);
        builder.ApplyConfiguration(new StudentProfileConfiguration());
        builder.ApplyConfiguration(new TeacherStudentEdgeConfiguration());
        builder.ApplyConfiguration(new StudentStudioEdgeConfiguration());
        builder.ApplyConfiguration(new FollowEdgeConfiguration());
        builder.ApplyConfiguration(new FollowBlockConfiguration());
    }
}
