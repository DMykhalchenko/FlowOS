// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Modules.Telegram.Infrastructure.Persistence;

public sealed class TelegramDbContext : DbContext
{
    public TelegramDbContext(DbContextOptions<TelegramDbContext> options) : base(options) { }

    public DbSet<TelegramIdentityBinding> TelegramIdentityBindings => Set<TelegramIdentityBinding>();
    public DbSet<TelegramBotConfig> TelegramBotConfigs => Set<TelegramBotConfig>();
    public DbSet<TelegramLinkCode> TelegramLinkCodes => Set<TelegramLinkCode>();
    internal DbSet<TelegramProcessedUpdate> TelegramProcessedUpdates => Set<TelegramProcessedUpdate>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);

        builder.Entity<TelegramIdentityBinding>(b =>
        {
            b.ToTable("telegram_identity_bindings", "telegram");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id)
             .HasConversion(id => id.Value, raw => new TelegramBindingId(raw))
             .HasColumnName("id");
            b.Property(x => x.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(x => x.TelegramUserId).HasColumnName("telegram_user_id");
            b.Property(x => x.TelegramChatId).HasColumnName("telegram_chat_id");
            b.Property(x => x.ActorId)
             .HasConversion(
                 new ValueConverter<PlatformActorId?, Guid?>(
                     id => id.HasValue ? id.Value.Value : default(Guid?),
                     raw => raw.HasValue ? new PlatformActorId(raw.Value) : default(PlatformActorId?)))
             .HasColumnName("actor_id")
             .IsRequired(false);
            b.Property(x => x.DisplayName).HasColumnName("display_name");
            b.Property(x => x.LanguageCode).HasColumnName("language_code");
            b.Property(x => x.Status).HasColumnName("status");
            b.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc");
            b.Property(x => x.ActivatedAtUtc).HasColumnName("activated_at_utc");
            b.Property(x => x.RevokedAtUtc).HasColumnName("revoked_at_utc");
            b.Property(x => x.RevocationReason).HasColumnName("revocation_reason");
            b.Property(x => x.LastSeenAtUtc).HasColumnName("last_seen_at_utc");
            b.Ignore(x => x.DomainEvents);

            b.HasIndex(nameof(TelegramIdentityBinding.TenantId), nameof(TelegramIdentityBinding.TelegramUserId))
             .IsUnique()
             .HasDatabaseName("IX_telegram_identity_bindings_tenant_user");

            b.HasIndex(nameof(TelegramIdentityBinding.TenantId), nameof(TelegramIdentityBinding.TelegramChatId))
             .HasFilter($"status = {(int)TelegramBindingStatus.Active}")
             .HasDatabaseName("IX_telegram_identity_bindings_tenant_chat_active");

            // The lookup EVERY dispatch performs — find the active binding for this person — had no index
            // at all while it was keyed on client_id: a sequential scan on the send path.
            //
            // UNIQUE as of #2685, and only now. #2671 deliberately left it non-unique, because nothing
            // enforced «one active binding per person» in the code: a second Telegram ACCOUNT gets its own
            // row (the natural key is telegram_user_id), so the constraint would have fired inside a bot
            // webhook that Telegram retries forever — the database asserting an invariant the code could
            // not yet honour, which relocates a bug rather than fixing it.
            //
            // `BindTelegramIdentityHandler` now honours it: connecting a new account REVOKES the previous
            // one («I moved»), so at most one row per person is ever Active. The index is the proof, not the
            // hope — without it, one missed path silently splits delivery again, and delivery would pick
            // whichever row the scan met first.
            b.HasIndex(nameof(TelegramIdentityBinding.TenantId), nameof(TelegramIdentityBinding.ActorId))
             .IsUnique()
             .HasFilter($"actor_id IS NOT NULL AND status = {(int)TelegramBindingStatus.Active}")
             .HasDatabaseName("IX_telegram_identity_bindings_tenant_actor_active");
        });

        // #2570 — the one-time code a deep link carries. It is a credential (whoever holds it can point a
        // Telegram account at that person's notifications), so the CODE ITSELF is uniquely indexed per
        // tenant: two rows can never claim the same secret, whatever a caller does.
        builder.Entity<TelegramLinkCode>(b =>
        {
            b.ToTable("telegram_link_codes", "telegram");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(x => x.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(x => x.Code).HasColumnName("code").HasMaxLength(64).IsRequired();
            b.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc");
            b.Property(x => x.ExpiresAtUtc).HasColumnName("expires_at_utc");
            b.Property(x => x.ConsumedAtUtc).HasColumnName("consumed_at_utc");

            b.HasIndex(nameof(TelegramLinkCode.TenantId), nameof(TelegramLinkCode.Code))
             .IsUnique()
             .HasDatabaseName("IX_telegram_link_codes_tenant_code");

            // #2591 — Consume() is check-then-act (read ConsumedAtUtc, then write it) with no lock in
            // between. Not exploitable (the precondition is already holding the victim's secret), but
            // single-use should be enforced by the DATABASE, not by hoping two requests never interleave.
            // A shadow uint row-version property is Npgsql's convention-based trigger for redirecting
            // storage to the PostgreSQL system column `xmin` (no real "Version" column is created) — the
            // UPDATE becomes conditional on the row being unchanged since it was read, so a second
            // concurrent Consume() loses the row match and throws DbUpdateConcurrencyException instead of
            // silently double-committing.
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
        });

        builder.Entity<TelegramBotConfig>(b =>
        {
            b.ToTable("telegram_bot_configs", "telegram");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(x => x.WebhookToken).HasColumnName("webhook_token").HasMaxLength(256);
            b.Property(x => x.WebhookSecret).HasColumnName("webhook_secret").HasMaxLength(256);
            b.Property(x => x.BotToken).HasColumnName("bot_token").HasMaxLength(256);
            b.Property(x => x.DefaultLocale).HasColumnName("default_locale").HasMaxLength(10);
            var enabledCommandsProp = b.Property(x => x.EnabledCommands)
             .HasColumnName("enabled_commands")
             .HasColumnType("text[]")
             .HasConversion(
                 v => v.ToArray(),
                 v => (IReadOnlyList<string>)v.ToList());
            enabledCommandsProp.Metadata.SetValueComparer(new ValueComparer<IReadOnlyList<string>>(
                (a, b) => a != null && b != null && a.SequenceEqual(b),
                v => v.Aggregate(0, (h, s) => HashCode.Combine(h, s.GetHashCode())),
                v => (IReadOnlyList<string>)v.ToList()));
            b.Property(x => x.IsEnabled).HasColumnName("is_enabled");
            b.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc");
            b.Property(x => x.UpdatedAtUtc).HasColumnName("updated_at_utc");

            b.HasIndex(x => x.WebhookToken)
             .IsUnique()
             .HasDatabaseName("IX_telegram_bot_configs_webhook_token");

            b.HasIndex(x => x.TenantId)
             .IsUnique()
             .HasDatabaseName("IX_telegram_bot_configs_tenant_id");
        });

        builder.Entity<TelegramProcessedUpdate>(b =>
        {
            b.ToTable("telegram_processed_updates", "telegram");
            b.HasKey(x => new { x.TenantId, x.UpdateId });
            b.Property(x => x.TenantId).HasColumnName("tenant_id");
            b.Property(x => x.UpdateId).HasColumnName("update_id");
            b.Property(x => x.ProcessedAt).HasColumnName("processed_at");

            b.HasIndex(x => x.ProcessedAt)
             .HasDatabaseName("IX_telegram_processed_updates_processed_at");
        });
    }
}
