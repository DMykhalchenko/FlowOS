// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Modules.Messenger.Infrastructure.Persistence;

public sealed class MessengerDbContext : DbContext
{
    public MessengerDbContext(DbContextOptions<MessengerDbContext> options) : base(options) { }

    public DbSet<MessengerIdentityBinding> MessengerIdentityBindings => Set<MessengerIdentityBinding>();
    public DbSet<MessengerPageConnection> MessengerPageConnections => Set<MessengerPageConnection>();
    public DbSet<MessengerLinkCode> MessengerLinkCodes => Set<MessengerLinkCode>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);

        builder.Entity<MessengerIdentityBinding>(b =>
        {
            b.ToTable("messenger_identity_bindings", "messenger");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id)
             .HasConversion(id => id.Value, raw => new MessengerBindingId(raw))
             .HasColumnName("id");
            b.Property(x => x.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(x => x.PageId)
             .HasConversion(id => id.Value, raw => new MetaPageId(raw))
             .HasColumnName("page_id")
             .HasMaxLength(128);
            b.Property(x => x.PageScopedUserId).HasColumnName("page_scoped_user_id").HasMaxLength(128);
            b.Property(x => x.Surface).HasColumnName("surface");
            b.Property(x => x.ActorId)
             .HasConversion(
                 new ValueConverter<PlatformActorId?, Guid?>(
                     id => id.HasValue ? id.Value.Value : default(Guid?),
                     raw => raw.HasValue ? new PlatformActorId(raw.Value) : default(PlatformActorId?)))
             .HasColumnName("actor_id")
             .IsRequired(false);
            b.Property(x => x.DisplayName).HasColumnName("display_name");
            b.Property(x => x.LocaleCode).HasColumnName("locale_code");
            b.Property(x => x.Status).HasColumnName("status");
            b.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc");
            b.Property(x => x.ActivatedAtUtc).HasColumnName("activated_at_utc");
            b.Property(x => x.RevokedAtUtc).HasColumnName("revoked_at_utc");
            b.Property(x => x.RevocationReason).HasColumnName("revocation_reason");
            b.Property(x => x.LastMessageAtUtc).HasColumnName("last_message_at_utc");
            b.Ignore(x => x.DomainEvents);

            // The natural key: one row per Page-Scoped User ID per (tenant, page, surface) — a PSID
            // only exists in the context of a specific Page, unlike Telegram's single global user id.
            b.HasIndex(nameof(MessengerIdentityBinding.TenantId), nameof(MessengerIdentityBinding.PageId),
                nameof(MessengerIdentityBinding.Surface), nameof(MessengerIdentityBinding.PageScopedUserId))
             .IsUnique()
             .HasDatabaseName("IX_messenger_identity_bindings_tenant_page_surface_psid");

            // One Active binding per (actor, page, surface) — mirrors Telegram's one-active-binding
            // -per-person index, scoped per Page+Surface because the same person's Facebook and
            // Instagram PSIDs for the same studio are genuinely separate identities.
            b.HasIndex(nameof(MessengerIdentityBinding.TenantId), nameof(MessengerIdentityBinding.ActorId),
                nameof(MessengerIdentityBinding.PageId), nameof(MessengerIdentityBinding.Surface))
             .IsUnique()
             .HasFilter($"status = {(int)MessengerBindingStatus.Active}")
             .HasDatabaseName("IX_messenger_identity_bindings_tenant_actor_page_surface_active");
        });

        builder.Entity<MessengerPageConnection>(b =>
        {
            b.ToTable("messenger_page_connections", "messenger");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(x => x.PageId)
             .HasConversion(id => id.Value, raw => new MetaPageId(raw))
             .HasColumnName("page_id")
             .HasMaxLength(128);
            b.Property(x => x.Surface).HasColumnName("surface");
            b.Property(x => x.PageAccessToken).HasColumnName("page_access_token").HasMaxLength(1024);
            b.Property(x => x.Username).HasColumnName("username").HasMaxLength(255);
            b.Property(x => x.Status).HasColumnName("status");
            b.Property(x => x.ConnectedAtUtc).HasColumnName("connected_at_utc");
            b.Property(x => x.LastHealthyAtUtc).HasColumnName("last_healthy_at_utc");
            b.Property(x => x.DegradedSinceUtc).HasColumnName("degraded_since_utc");
            b.Property(x => x.DegradeReason).HasColumnName("degrade_reason");
            b.Property(x => x.DisconnectedAtUtc).HasColumnName("disconnected_at_utc");
            b.Ignore(x => x.DomainEvents);

            b.HasIndex(nameof(MessengerPageConnection.TenantId), nameof(MessengerPageConnection.PageId),
                nameof(MessengerPageConnection.Surface))
             .IsUnique()
             .HasDatabaseName("IX_messenger_page_connections_tenant_page_surface");

            // The dispatcher's honest-failure lookup: is there ANY live connection for this
            // tenant+surface. Partial index on non-Disconnected keeps that scan cheap.
            b.HasIndex(nameof(MessengerPageConnection.TenantId), nameof(MessengerPageConnection.Surface))
             .HasFilter($"status <> {(int)MessengerPageConnectionStatus.Disconnected}")
             .HasDatabaseName("IX_messenger_page_connections_tenant_surface_live");
        });

        builder.Entity<MessengerLinkCode>(b =>
        {
            b.ToTable("messenger_link_codes", "messenger");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(x => x.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(x => x.Surface).HasColumnName("surface");
            b.Property(x => x.Code).HasColumnName("code").HasMaxLength(64).IsRequired();
            b.Property(x => x.IssuedAtUtc).HasColumnName("issued_at_utc");
            b.Property(x => x.ExpiresAtUtc).HasColumnName("expires_at_utc");
            b.Property(x => x.ConsumedAtUtc).HasColumnName("consumed_at_utc");

            b.HasIndex(nameof(MessengerLinkCode.TenantId), nameof(MessengerLinkCode.Code))
             .IsUnique()
             .HasDatabaseName("IX_messenger_link_codes_tenant_code");

            // Same discipline as TelegramLinkCode (#2591): Consume() is check-then-act with no lock in
            // between, so single-use is enforced by the DATABASE via a shadow row-version property
            // mapped to PostgreSQL's `xmin` system column — a second concurrent Consume() loses the row
            // match and throws DbUpdateConcurrencyException instead of silently double-committing.
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
        });
    }
}
