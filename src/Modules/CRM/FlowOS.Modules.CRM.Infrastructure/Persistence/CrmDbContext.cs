// SPDX-License-Identifier: Apache-2.0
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
    public DbSet<ClientInvitation> ClientInvitations => Set<ClientInvitation>();
    public DbSet<BackfillRun> BackfillRuns => Set<BackfillRun>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);

        // The mark «done» of a startup backfill (#8286 step 2b): one row per job, by name.
        builder.Entity<BackfillRun>(b =>
        {
            b.ToTable("backfill_runs", "crm");
            b.HasKey(r => r.Name);
            b.Property(r => r.Name).HasColumnName("name").HasMaxLength(100);
            b.Property(r => r.CompletedAtUtc).HasColumnName("completed_at_utc");
            b.Property(r => r.Summary).HasColumnName("summary").HasMaxLength(1000);
        });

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
            b.Property(c => c.MarketingRefusedAt).HasColumnName("marketing_refused_at");
            // DEC-281 item 2 — «Новини простору»; jsonb, NULL = no mailings.
            b.Property(c => c.MarketingConsent)
             .HasColumnName("marketing_consent")
             .HasColumnType("jsonb")
             .HasConversion(
                 v => v == null ? null : System.Text.Json.JsonSerializer.Serialize(v, (System.Text.Json.JsonSerializerOptions?)null),
                 v => string.IsNullOrEmpty(v) ? null : System.Text.Json.JsonSerializer.Deserialize<MarketingConsent>(v, (System.Text.Json.JsonSerializerOptions?)null));
            b.Property(c => c.RelationshipStartedAt).HasColumnName("relationship_started_at");
            // A STRING (the append-only reason on ClientOrigin), nullable: a row that predates the field has none.
            b.Property(c => c.Origin).HasColumnName("origin").HasConversion<string>().HasMaxLength(32).IsRequired(false);
            // DEC-282 item 5 — the visitor typed this phone and nothing proved it; false for every earlier row.
            b.Property(c => c.IsPhoneUnconfirmed).HasColumnName("is_phone_unconfirmed").HasDefaultValue(false);
            // #11044 — the phone is the linked account's, kept in step with it; false for every earlier row (nothing recorded where those came from) and for a number the space typed.
            b.Property(c => c.PhoneFromAccount).HasColumnName("phone_from_account").HasDefaultValue(false);

            // The roster's only honest axis (#2542) — «who joined, and when». Indexed because that is
            // exactly how it will be read: a tenant's clients, newest first, in a window.
            b.HasIndex(c => new { c.TenantId, c.RelationshipStartedAt })
             .HasDatabaseName("ix_clients_tenant_relationship_started");
            b.Property(c => c.IsErased).HasColumnName("is_erased").HasDefaultValue(false);
            b.Property(c => c.MergedIntoClientId)
             .HasColumnName("merged_into_client_id")
             .HasConversion(new ValueConverter<ClientId?, Guid?>(
                 id => id.HasValue ? id.Value.Value : default(Guid?),
                 raw => raw.HasValue ? new ClientId(raw.Value) : default(ClientId?)));
            b.Property(c => c.GuardianActorId)
             .HasConversion(
                 new ValueConverter<PlatformActorId?, Guid?>(
                     id => id.HasValue ? id.Value.Value : default(Guid?),
                     raw => raw.HasValue ? new PlatformActorId(raw.Value) : default(PlatformActorId?)))
             .HasColumnName("guardian_actor_id")
             .IsRequired(false);
            b.HasIndex(nameof(Client.GuardianActorId))
             .HasFilter("\"guardian_actor_id\" IS NOT NULL")
             .HasDatabaseName("ix_clients_guardian_actor");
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

        builder.Entity<ClientInvitation>(b =>
        {
            b.ToTable("client_invitations", "crm");
            b.HasKey(i => i.Id);
            b.Property(i => i.Id)
             .HasConversion(id => id.Value, raw => new ClientInvitationId(raw))
             .HasColumnName("id");
            b.Property(i => i.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(i => i.ClientId)
             .HasConversion(id => id.Value, raw => new ClientId(raw))
             .HasColumnName("client_id");
            b.Property(i => i.Token)
             .HasConversion(t => t.Value, raw => new InvitationToken(raw))
             .HasColumnName("token")
             .HasMaxLength(64);
            b.Property(i => i.Status).HasColumnName("status");
            b.Property(i => i.CreatedAt).HasColumnName("created_at");
            b.Property(i => i.ExpiresAt).HasColumnName("expires_at");
            b.Property(i => i.AcceptedAt).HasColumnName("accepted_at");
            b.Property(i => i.AcceptedBy)
             .HasConversion(
                 new ValueConverter<PlatformActorId?, Guid?>(
                     id => id.HasValue ? id.Value.Value : default(Guid?),
                     raw => raw.HasValue ? new PlatformActorId(raw.Value) : default(PlatformActorId?)))
             .HasColumnName("accepted_by")
             .IsRequired(false);
            b.Ignore(i => i.DomainEvents);

            // Globally unique, and looked up WITHOUT a tenant: the person holding the token has no session,
            // so the token is what resolves the tenant — not the other way round (IClientInvitationRepository).
            b.HasIndex(nameof(ClientInvitation.Token))
             .IsUnique()
             .HasDatabaseName("uq_client_invitations_token");
            b.HasIndex(nameof(ClientInvitation.TenantId), nameof(ClientInvitation.ClientId))
             .HasDatabaseName("ix_client_invitations_tenant_client");
        });
    }
}
