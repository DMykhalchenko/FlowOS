// SPDX-License-Identifier: Apache-2.0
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
    public DbSet<FollowEdge> FollowEdges => Set<FollowEdge>();
    public DbSet<FollowBlock> FollowBlocks => Set<FollowBlock>();
    public DbSet<TeacherClientAct> TeacherClientActs => Set<TeacherClientAct>();
    public DbSet<TeacherClientProfile> TeacherClientProfiles => Set<TeacherClientProfile>();
    public DbSet<SessionInterestRequest> SessionInterestRequests => Set<SessionInterestRequest>();
    public DbSet<SeekMatchNotice> SeekMatchNotices => Set<SeekMatchNotice>();
    public DbSet<TeacherStudentInvitation> TeacherStudentInvitations => Set<TeacherStudentInvitation>();
    public DbSet<CollaborationRecommendation> CollaborationRecommendations => Set<CollaborationRecommendation>();
    public DbSet<ContactRequest> ContactRequests => Set<ContactRequest>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);
        builder.ApplyConfiguration(new StudentProfileConfiguration());
        builder.ApplyConfiguration(new TeacherStudentEdgeConfiguration());
        builder.ApplyConfiguration(new FollowEdgeConfiguration());
        builder.ApplyConfiguration(new FollowBlockConfiguration());
        builder.ApplyConfiguration(new TeacherClientActConfiguration());
        builder.ApplyConfiguration(new TeacherClientProfileConfiguration());
        builder.ApplyConfiguration(new SessionInterestRequestConfiguration());
        builder.ApplyConfiguration(new SeekMatchNoticeConfiguration());
        builder.ApplyConfiguration(new TeacherStudentInvitationConfiguration());
        builder.ApplyConfiguration(new CollaborationRecommendationConfiguration());
        builder.ApplyConfiguration(new ContactRequestConfiguration());
    }
}
