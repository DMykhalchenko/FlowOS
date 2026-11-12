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
    // The status column holds the enum NAME (DEC-167), so the partial-index predicate is built from it
    // rather than repeating the literal — renaming the member then moves the filter with it.
    private static readonly string ActiveFilter = $"status = '{nameof(PlatformMessengerBindingStatus.Active)}'";

    public MessengerDbContext(DbContextOptions<MessengerDbContext> options) : base(options) { }

    public DbSet<MessengerIdentityBinding> MessengerIdentityBindings => Set<MessengerIdentityBinding>();
    public DbSet<MessengerPageConnection> MessengerPageConnections => Set<MessengerPageConnection>();
    public DbSet<MessengerLinkCode> MessengerLinkCodes => Set<MessengerLinkCode>();
    public DbSet<PlatformMessengerBinding> PlatformMessengerBindings => Set<PlatformMessengerBinding>();
    public DbSet<PractitionerInstagramConnection> PractitionerInstagramConnections => Set<PractitionerInstagramConnection>();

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
            b.Property(x => x.PageName).HasColumnName("page_name").HasMaxLength(255);
            b.Property(x => x.TokenGrant).HasColumnName("token_grant").HasMaxLength(32).HasConversion<string>();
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

        // #7121 / DEC-167 — the person-level binding on the platform Page. No tenant column: the
        // aggregate is IPlatformOwned.
        builder.Entity<PlatformMessengerBinding>(b =>
        {
            b.ToTable("platform_messenger_bindings", "messenger");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(x => x.Surface).HasColumnName("surface");
            b.Property(x => x.PageId)
             .HasConversion(id => id.Value, raw => new MetaPageId(raw))
             .HasColumnName("page_id")
             .HasMaxLength(128);
            b.Property(x => x.Code).HasColumnName("code")
             .HasMaxLength(PlatformMessengerBinding.CodeMaxLength).IsRequired();
            b.Property(x => x.PageScopedUserId).HasColumnName("page_scoped_user_id").HasMaxLength(128);
            b.Property(x => x.DisplayName).HasColumnName("display_name");
            b.Property(x => x.LocaleCode).HasColumnName("locale_code");
            // A string, not an ordinal (DEC-167): nothing to renumber, and the partial indexes below
            // read as what they mean.
            b.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(16);
            b.Property(x => x.FailureCode).HasColumnName("failure_code");
            b.Property(x => x.RevocationReason).HasColumnName("revocation_reason");
            b.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc");
            b.Property(x => x.ExpiresAtUtc).HasColumnName("expires_at_utc");
            b.Property(x => x.ActivatedAtUtc).HasColumnName("activated_at_utc");
            b.Property(x => x.RevokedAtUtc).HasColumnName("revoked_at_utc");
            b.Property(x => x.LastMessageAtUtc).HasColumnName("last_message_at_utc");
            b.Ignore(x => x.DomainEvents);

            // The code is the whole claim and there is no tenant to scope it by: globally unique.
            b.HasIndex(x => x.Code).IsUnique().HasDatabaseName("IX_platform_messenger_bindings_code");

            // At most one ACTIVE binding per (person, surface) — Facebook and Instagram are independent.
            b.HasIndex(x => new { x.ActorId, x.Surface })
             .IsUnique()
             .HasFilter(ActiveFilter)
             .HasDatabaseName("IX_platform_messenger_bindings_actor_surface_active");

            // One person cannot take another's PSID: unique per (page, surface, PSID) among active rows.
            b.HasIndex(x => new { x.PageId, x.Surface, x.PageScopedUserId })
             .IsUnique()
             .HasFilter(ActiveFilter)
             .HasDatabaseName("IX_platform_messenger_bindings_page_surface_psid_active");

            b.HasIndex(x => x.ActorId).HasDatabaseName("IX_platform_messenger_bindings_actor");

            // Activate() is check-then-act with no lock; a redelivered webhook must lose the row match
            // rather than double-commit (same discipline as MessengerLinkCode, #2591).
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
        });

        // Meta v2 L1 (#10243) — a teacher's own Instagram, confirmed through Instagram Login. IPlatformOwned: no tenant column.
        builder.Entity<PractitionerInstagramConnection>(b =>
        {
            b.ToTable("practitioner_instagram_connections", "messenger");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(x => x.InstagramUserId).HasColumnName("instagram_user_id")
             .HasMaxLength(PractitionerInstagramConnection.InstagramUserIdMaxLength).IsRequired();
            b.Property(x => x.Username).HasColumnName("username")
             .HasMaxLength(PractitionerInstagramConnection.UsernameMaxLength).IsRequired();
            b.Property(x => x.AccountType).HasColumnName("account_type").HasMaxLength(32);
            b.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(16);
            b.Property(x => x.ConnectedAtUtc).HasColumnName("connected_at_utc");
            b.Property(x => x.DisconnectedAtUtc).HasColumnName("disconnected_at_utc");
            b.Ignore(x => x.DomainEvents);

            // One row per person: reconnecting updates it.
            b.HasIndex(x => x.ActorId).IsUnique().HasDatabaseName("IX_practitioner_instagram_connections_actor");

            // One person per live Instagram account — the handler checks first, this holds it under a race.
            b.HasIndex(x => x.InstagramUserId)
             .IsUnique()
             .HasFilter($"status = '{nameof(PractitionerInstagramConnectionStatus.Connected)}'")
             .HasDatabaseName("IX_practitioner_instagram_connections_ig_user_connected");
        });
    }
}
