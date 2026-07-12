using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Modules.CRM.Infrastructure.Persistence;

public sealed class CrmDbContext : DbContext
{
    public CrmDbContext(DbContextOptions<CrmDbContext> options) : base(options) { }

    public DbSet<Client> Clients => Set<Client>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);

        builder.Entity<Client>(b =>
        {
            b.ToTable("clients", "crm");
            b.HasKey(c => c.Id);
            b.Property(c => c.Id)
             .HasConversion(id => id.Value, raw => new ClientId(raw))
             .HasColumnName("id");
            b.Property(c => c.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(c => c.FirstName).HasColumnName("first_name").HasMaxLength(100);
            b.Property(c => c.LastName).HasColumnName("last_name").HasMaxLength(100);
            b.Property(c => c.Email).HasColumnName("email").HasMaxLength(256);
            b.Property(c => c.Phone).HasColumnName("phone").HasMaxLength(50);
            b.Property(c => c.Status).HasColumnName("status");
            b.Property(c => c.GdprConsentGiven).HasColumnName("gdpr_consent_given").HasDefaultValue(false);
            b.Property(c => c.GdprConsentAt).HasColumnName("gdpr_consent_at");
            b.Property(c => c.RelationshipStartedAt).HasColumnName("relationship_started_at");

            // The roster's only honest axis (#2542) — «who joined, and when». Indexed because that is
            // exactly how it will be read: a tenant's clients, newest first, in a window.
            b.HasIndex(c => new { c.TenantId, c.RelationshipStartedAt })
             .HasDatabaseName("ix_clients_tenant_relationship_started");
            b.Property(c => c.IsErased).HasColumnName("is_erased").HasDefaultValue(false);
            b.Property(c => c.LinkedActorId)
             .HasConversion(
                 new ValueConverter<PlatformActorId?, Guid?>(
                     id => id.HasValue ? id.Value.Value : default(Guid?),
                     raw => raw.HasValue ? new PlatformActorId(raw.Value) : default(PlatformActorId?)))
             .HasColumnName("linked_actor_id")
             .IsRequired(false);
            b.Ignore(c => c.DomainEvents);

            b.HasIndex(nameof(Client.TenantId)).HasDatabaseName("ix_clients_tenant_id");
            b.HasIndex(nameof(Client.TenantId), nameof(Client.Email))
             .IsUnique()
             .HasDatabaseName("uq_clients_tenant_email");
            // One actor = one Client per tenant; partial (WHERE linked_actor_id IS NOT NULL).
            b.HasIndex(nameof(Client.TenantId), nameof(Client.LinkedActorId))
             .IsUnique()
             .HasFilter("\"linked_actor_id\" IS NOT NULL")
             .HasDatabaseName("uq_clients_tenant_linked_actor");
        });
    }
}
