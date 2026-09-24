// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Compliance.Domain.Aggregates;
using FlowOS.Modules.Compliance.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Modules.Compliance.Infrastructure.Persistence;

public sealed class ComplianceDbContext : DbContext
{
    public ComplianceDbContext(DbContextOptions<ComplianceDbContext> options) : base(options) { }

    public DbSet<ContactDisclosure> ContactDisclosures => Set<ContactDisclosure>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // ADR-0015 — universal, not per-module: every DbContext maps the outbox regardless of whether its
        // aggregates ever actually raise an event (DomainEventOutboxGuardTests). ContactDisclosure never
        // does (it is a terminal audit fact, not a domain event) — b.Ignore(DomainEvents) below is the
        // required EF mapping hygiene that goes with this, not an opt-out.
        builder.AddOutbox(ownsMigration: false);

        // Durable and queryable, not a log line (Deferred Controls rule #1) — an ordinary Postgres table
        // is the whole mechanism.
        builder.Entity<ContactDisclosure>(b =>
        {
            b.ToTable("contact_disclosures", "compliance");
            b.HasKey(d => d.Id);
            b.Property(d => d.Id)
             .HasConversion(id => id.Value, raw => new ContactDisclosureId(raw))
             .HasColumnName("id");
            b.Property(d => d.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(d => d.ViewerActorId)
             .HasConversion(
                 new ValueConverter<PlatformActorId, Guid>(id => id.Value, raw => new PlatformActorId(raw)))
             .HasColumnName("viewer_actor_id");
            b.Property(d => d.SubjectKind).HasColumnName("subject_kind");
            b.Property(d => d.SubjectId).HasColumnName("subject_id");
            b.Property(d => d.DisclosedAt).HasColumnName("disclosed_at");
            b.Ignore(d => d.DomainEvents);

            // The read shape this control exists for: "what has this viewer looked at, and when" —
            // never queried by subject or by tenant alone.
            b.HasIndex(nameof(ContactDisclosure.TenantId), nameof(ContactDisclosure.ViewerActorId), nameof(ContactDisclosure.DisclosedAt))
             .HasDatabaseName("ix_contact_disclosures_tenant_viewer_disclosed");
        });
    }
}
