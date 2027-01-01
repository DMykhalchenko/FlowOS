// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence;

// Platform-scoped context — no TenantId global filter. TeacherSeekRequest and TeacherSeekResponse are the two ITenantOwned types here (a space's
// request, #12156): their reads name the tenant in the repository, not in a filter.
// StudentProfile, TeacherStudentEdge implement IPlatformOwned. The student→teacher follow leg
// (StudentTeacherEdge) was retired in #2191 — follow converged onto FollowEdge.
public sealed class RelationshipsDbContext : DbContext
{
    public RelationshipsDbContext(DbContextOptions<RelationshipsDbContext> options) : base(options) { }

    public DbSet<StudentProfile> StudentProfiles => Set<StudentProfile>();
    public DbSet<TeacherStudentEdge> TeacherStudentEdges => Set<TeacherStudentEdge>();
    public DbSet<FollowEdge> FollowEdges => Set<FollowEdge>();
    public DbSet<FollowBlock> FollowBlocks => Set<FollowBlock>();
    public DbSet<FollowRefusal> FollowRefusals => Set<FollowRefusal>();
    public DbSet<TeacherClientAct> TeacherClientActs => Set<TeacherClientAct>();
    public DbSet<TeacherClientProfile> TeacherClientProfiles => Set<TeacherClientProfile>();
    public DbSet<SessionInterestRequest> SessionInterestRequests => Set<SessionInterestRequest>();
    public DbSet<SeekMatchNotice> SeekMatchNotices => Set<SeekMatchNotice>();
    public DbSet<TeacherStudentInvitation> TeacherStudentInvitations => Set<TeacherStudentInvitation>();
    public DbSet<CollaborationRecommendation> CollaborationRecommendations => Set<CollaborationRecommendation>();
    public DbSet<ContactRequest> ContactRequests => Set<ContactRequest>();
    public DbSet<TeacherSeekRequest> TeacherSeekRequests => Set<TeacherSeekRequest>();
    public DbSet<TeacherSeekResponse> TeacherSeekResponses => Set<TeacherSeekResponse>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);
        builder.ApplyConfiguration(new StudentProfileConfiguration());
        builder.ApplyConfiguration(new TeacherStudentEdgeConfiguration());
        builder.ApplyConfiguration(new FollowEdgeConfiguration());
        builder.ApplyConfiguration(new FollowBlockConfiguration());
        builder.ApplyConfiguration(new FollowRefusalConfiguration());
        builder.ApplyConfiguration(new TeacherClientActConfiguration());
        builder.ApplyConfiguration(new TeacherClientProfileConfiguration());
        builder.ApplyConfiguration(new SessionInterestRequestConfiguration());
        builder.ApplyConfiguration(new SeekMatchNoticeConfiguration());
        builder.ApplyConfiguration(new TeacherStudentInvitationConfiguration());
        builder.ApplyConfiguration(new CollaborationRecommendationConfiguration());
        builder.ApplyConfiguration(new ContactRequestConfiguration());
        builder.ApplyConfiguration(new TeacherSeekRequestConfiguration());
        builder.ApplyConfiguration(new TeacherSeekResponseConfiguration());
    }
}
