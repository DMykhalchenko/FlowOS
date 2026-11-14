// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.Invitations;
using FlowOS.Modules.Practitioner.Domain.Feeds;
using FlowOS.Modules.Practitioner.Domain.HostFacet;
using FlowOS.Modules.Practitioner.Domain.Hiding;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using FlowOS.Modules.Practitioner.Domain.Mastery;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

// Platform-scoped context — no TenantId global filter.
// PractitionerProfile and TrustLedger implement IPlatformOwned (no TenantId).
// StudioCollaboration implements ITenantOwned and lives here because the Practitioner
// module owns its persistence, but it carries TenantId for cross-tenant queries.
public sealed class PractitionerDbContext : DbContext
{
    public PractitionerDbContext(DbContextOptions<PractitionerDbContext> options) : base(options) { }

    public DbSet<PractitionerProfile> PractitionerProfiles => Set<PractitionerProfile>();
    public DbSet<TrustLedger> TrustLedgers => Set<TrustLedger>();
    public DbSet<DisciplineMastery> DisciplineMasteries => Set<DisciplineMastery>();
    public DbSet<MasteryOccurrenceCredit> MasteryOccurrenceCredits => Set<MasteryOccurrenceCredit>();
    public DbSet<StudioCollaboration> StudioCollaborations => Set<StudioCollaboration>();
    public DbSet<InstructorInvitation> InstructorInvitations => Set<InstructorInvitation>();
    public DbSet<HostFacetActivation> HostFacetActivations => Set<HostFacetActivation>();
    public DbSet<PractitionerIntegration> PractitionerIntegrations => Set<PractitionerIntegration>();
    public DbSet<PractitionerFeedToken> PractitionerFeedTokens => Set<PractitionerFeedToken>();
    public DbSet<PractitionerCalendarSyncRecord> PractitionerCalendarSyncRecords => Set<PractitionerCalendarSyncRecord>();
    public DbSet<MeetLinkRequest> MeetLinkRequests => Set<MeetLinkRequest>();
    public DbSet<PractitionerCalendarBusyBlock> PractitionerCalendarBusyBlocks => Set<PractitionerCalendarBusyBlock>();
    public DbSet<HiddenActor> HiddenActors => Set<HiddenActor>();
    public DbSet<HidingProjectionState> HidingProjectionStates => Set<HidingProjectionState>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);
        builder.ApplyConfiguration(new PractitionerProfileConfiguration());
        builder.ApplyConfiguration(new TrustLedgerConfiguration());
        builder.ApplyConfiguration(new DisciplineMasteryConfiguration());
        builder.ApplyConfiguration(new MasteryOccurrenceCreditConfiguration());
        builder.ApplyConfiguration(new StudioCollaborationConfiguration());
        builder.ApplyConfiguration(new InstructorInvitationConfiguration());
        builder.ApplyConfiguration(new HostFacetConfiguration());
        builder.ApplyConfiguration(new PractitionerIntegrationConfiguration());
        builder.ApplyConfiguration(new PractitionerFeedTokenConfiguration());
        builder.ApplyConfiguration(new PractitionerCalendarSyncRecordConfiguration());
        builder.ApplyConfiguration(new MeetLinkRequestConfiguration());
        builder.ApplyConfiguration(new PractitionerCalendarBusyBlockConfiguration());
        builder.ApplyConfiguration(new HiddenActorConfiguration());
        builder.ApplyConfiguration(new HidingProjectionStateConfiguration());
    }
}
