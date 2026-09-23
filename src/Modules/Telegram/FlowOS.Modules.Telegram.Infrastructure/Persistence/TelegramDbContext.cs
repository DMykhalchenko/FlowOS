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
    public DbSet<TelegramAnnouncementChannel> TelegramAnnouncementChannels => Set<TelegramAnnouncementChannel>();
    public DbSet<TelegramGroupLinkCode> TelegramGroupLinkCodes => Set<TelegramGroupLinkCode>();
    public DbSet<TelegramBindingAdoptionCode> TelegramBindingAdoptionCodes => Set<TelegramBindingAdoptionCode>();
    public DbSet<PlatformTelegramBinding> PlatformTelegramBindings => Set<PlatformTelegramBinding>();
    public DbSet<TelegramSignInCode> TelegramSignInCodes => Set<TelegramSignInCode>();
    internal DbSet<TelegramProcessedUpdate> TelegramProcessedUpdates => Set<TelegramProcessedUpdate>();
    internal DbSet<TelegramAnnouncementDelivery> TelegramAnnouncementDeliveries => Set<TelegramAnnouncementDelivery>();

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
             .HasColumnName("enabled_commands");
            // #1907 — EF's type-mapping source reasons about this property by its declared clr type
            // (IReadOnlyList<string>, a collection). With no built-in converter for the
            // IReadOnlyList<string> -> string[] pair, it falls back to its own primitive-collection-to-
            // JSON-string mapping and then fails composing THAT with our converter (exact-type-match
            // composition; 'string[]' isn't 'IEnumerable<string>') — on every provider but Npgsql, which
            // has its own text[] handling that never reaches this path. Only Npgsql needs the conversion
            // and the real array column type; InMemory stores the IReadOnlyList<string> natively once we
            // stay out of its way.
            if (Database.ProviderName != "Microsoft.EntityFrameworkCore.InMemory")
            {
                enabledCommandsProp
                    .HasColumnType("text[]")
                    .HasConversion(
                        v => v.ToArray(),
                        v => (IReadOnlyList<string>)v.ToList());
            }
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

        // #4504/#4527/#4528 — a studio-owned group registered to receive the studio's own announcements.
        // "One group serves at most one tenant" is enforced by a partial unique index on telegram_chat_id
        // ALONE (not compound with tenant_id) WHERE status = 'Active' — the same shape as
        // OneActiveTelegramBindingPerPerson, but cross-tenant on purpose: the invariant is that no two
        // tenants can simultaneously claim the same chat, not merely that one tenant can't claim it twice.
        builder.Entity<TelegramAnnouncementChannel>(b =>
        {
            b.ToTable("telegram_announcement_channels", "telegram");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id)
             .HasConversion(id => id.Value, raw => new TelegramAnnouncementChannelId(raw))
             .HasColumnName("id");
            b.Property(x => x.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(x => x.TelegramChatId).HasColumnName("telegram_chat_id");
            b.Property(x => x.ChatTitle).HasColumnName("chat_title").HasMaxLength(256);
            b.Property(x => x.Status).HasColumnName("status");
            b.Property(x => x.RegisteredByActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("registered_by_actor_id");
            b.Property(x => x.RegisteredAtUtc).HasColumnName("registered_at_utc");
            b.Property(x => x.RevokedByActorId)
             .HasConversion(
                 new ValueConverter<PlatformActorId?, Guid?>(
                     id => id.HasValue ? id.Value.Value : default(Guid?),
                     raw => raw.HasValue ? new PlatformActorId(raw.Value) : default(PlatformActorId?)))
             .HasColumnName("revoked_by_actor_id")
             .IsRequired(false);
            b.Property(x => x.RevokedAtUtc).HasColumnName("revoked_at_utc");
            b.Property(x => x.RevocationReason).HasColumnName("revocation_reason");
            b.Ignore(x => x.DomainEvents);

            b.HasIndex(nameof(TelegramAnnouncementChannel.TelegramChatId))
             .IsUnique()
             .HasFilter($"status = {(int)TelegramAnnouncementChannelStatus.Active}")
             .HasDatabaseName("IX_telegram_announcement_channels_chat_active");

            b.HasIndex(nameof(TelegramAnnouncementChannel.TenantId))
             .HasDatabaseName("IX_telegram_announcement_channels_tenant");
        });

        // #4504/#4527/#4528 — the proof a code holder is both a tenant host and (once confirmed live
        // against Telegram) an admin of the target group. Same single-use/short-lived shape as
        // TelegramLinkCode, including the xmin optimistic-concurrency token (#2591's contract, reused
        // verbatim by ITelegramGroupLinkCodeRepository.SaveChangesAsync).
        builder.Entity<TelegramGroupLinkCode>(b =>
        {
            b.ToTable("telegram_group_link_codes", "telegram");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(x => x.IssuedByActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("issued_by_actor_id");
            b.Property(x => x.Code).HasColumnName("code").HasMaxLength(64).IsRequired();
            b.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc");
            b.Property(x => x.ExpiresAtUtc).HasColumnName("expires_at_utc");
            b.Property(x => x.ConsumedAtUtc).HasColumnName("consumed_at_utc");

            b.HasIndex(nameof(TelegramGroupLinkCode.TenantId), nameof(TelegramGroupLinkCode.Code))
             .IsUnique()
             .HasDatabaseName("IX_telegram_group_link_codes_tenant_code");

            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
        });

        // #4514 — the reverse of TelegramLinkCode above: the BOT issues this on a bare /start, the WEB
        // consumes it. Same single-use/short-lived/tenant-scoped shape, including the xmin optimistic-
        // concurrency token (#2591's contract, reused verbatim by
        // ITelegramBindingAdoptionCodeRepository.SaveChangesAsync).
        builder.Entity<TelegramBindingAdoptionCode>(b =>
        {
            b.ToTable("telegram_binding_adoption_codes", "telegram");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(x => x.TelegramUserId).HasColumnName("telegram_user_id");
            b.Property(x => x.Code).HasColumnName("code").HasMaxLength(16).IsRequired();
            b.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc");
            b.Property(x => x.ExpiresAtUtc).HasColumnName("expires_at_utc");
            b.Property(x => x.ConsumedAtUtc).HasColumnName("consumed_at_utc");

            b.HasIndex(nameof(TelegramBindingAdoptionCode.TenantId), nameof(TelegramBindingAdoptionCode.Code))
             .IsUnique()
             .HasDatabaseName("IX_telegram_binding_adoption_codes_tenant_code");

            b.HasIndex(
                    nameof(TelegramBindingAdoptionCode.TenantId), nameof(TelegramBindingAdoptionCode.TelegramUserId))
             .HasDatabaseName("IX_telegram_binding_adoption_codes_tenant_telegram_user");

            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
        });

        // #4823 / DEC-101 — the PLATFORM bot's binding. Note what is absent: no tenant_id column, and
        // therefore no tenant in either index. That is the whole point of the entity (ADR-0005:
        // "Identity binding is PlatformActorId-scoped"), so a future reader who adds one has not
        // completed it — they have turned it back into TelegramIdentityBinding.
        builder.Entity<PlatformTelegramBinding>(b =>
        {
            b.ToTable("platform_telegram_bindings", "telegram");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(x => x.Code).HasColumnName("code")
                .HasMaxLength(PlatformTelegramBinding.CodeMaxLength).IsRequired();
            b.Property(x => x.TelegramUserId).HasColumnName("telegram_user_id");
            b.Property(x => x.TelegramChatId).HasColumnName("telegram_chat_id");
            b.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc");
            b.Property(x => x.ExpiresAtUtc).HasColumnName("expires_at_utc");
            b.Property(x => x.ActivatedAtUtc).HasColumnName("activated_at_utc");

            // The code is the whole claim, so it is globally unique — there is no tenant to scope it by,
            // and two people must never be able to hold the same one.
            b.HasIndex(x => x.Code)
             .IsUnique()
             .HasDatabaseName("IX_platform_telegram_bindings_code");

            // The lookup the webhook makes on every contact share: which person is this Telegram account?
            // NOT unique — a person may verify again later, leaving an older activated row behind.
            b.HasIndex(x => x.TelegramUserId)
             .HasDatabaseName("IX_platform_telegram_bindings_telegram_user");

            b.HasIndex(x => x.ActorId)
             .HasDatabaseName("IX_platform_telegram_bindings_actor");

            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();

            // #5975 — the interceptor reads DomainEvents off the instance at runtime; this is mapping
            // hygiene, not an opt-out (AGENTS.md → Architecture Rules).
            b.Ignore(x => x.DomainEvents);
        });

        // #5136 — the sign-in door's code. Platform-global (IPlatformGlobal): no tenant, and no actor
        // either, because at issue time nobody is signed in. See the entity for why that is the whole
        // difference from the three codes above it.
        builder.Entity<TelegramSignInCode>(b =>
        {
            b.ToTable("telegram_sign_in_codes", "telegram");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.Code).HasColumnName("code").HasMaxLength(32).IsRequired();
            b.Property(x => x.SessionSecretHash).HasColumnName("session_secret_hash").HasMaxLength(128).IsRequired();
            b.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc");
            b.Property(x => x.ExpiresAtUtc).HasColumnName("expires_at_utc");
            b.Property(x => x.ClaimedTelegramUserId).HasColumnName("claimed_telegram_user_id");
            b.Property(x => x.ClaimedAtUtc).HasColumnName("claimed_at_utc");

            // #5326. Required with an empty-string default rather than nullable: a row minted before this
            // change has no number, and a NULL one would read as "this door does not need confirming"
            // exactly where the gate must hold. Empty matches no input Confirm() will accept (it trims
            // and compares ordinally, and the bot only ever forwards a two-digit message), so an old row
            // fails closed and its owner starts again — the codes live minutes, so this is a window, not
            // a migration problem.
            b.Property(x => x.ConfirmationNumber).HasColumnName("confirmation_number").HasMaxLength(8)
             .IsRequired().HasDefaultValue(string.Empty);
            b.Property(x => x.ConfirmationAttempts).HasColumnName("confirmation_attempts").HasDefaultValue(0);
            b.Property(x => x.ConfirmedAtUtc).HasColumnName("confirmed_at_utc");

            b.Property(x => x.ResolvedAtUtc).HasColumnName("resolved_at_utc");
            b.Property(x => x.ConsumedAtUtc).HasColumnName("consumed_at_utc");

            // Half the claim, so it must be unique on its own — the other half is the session secret,
            // which is never a lookup key and therefore never indexed.
            b.HasIndex(x => x.Code)
             .IsUnique()
             .HasDatabaseName("IX_telegram_sign_in_codes_code");

            // xmin is not boilerplate here. Consume() refuses a second spend by reading ConsumedAtUtc,
            // and that check is TOCTOU on its own: two requests can both read an unconsumed row and both
            // write it. For a phone binding a lost race costs a duplicate row; here it would issue a
            // SECOND SESSION from one code, which is the thing the whole door exists to make impossible.
            // The row version is what actually refuses the second writer.
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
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

        // #6054 — the outbound counterpart to TelegramProcessedUpdate above: one row per outbox message
        // that has already been fanned out to a studio's Telegram groups, keyed on the message id itself
        // (globally unique, so no tenant needs to be part of the key). Checked by StudioAnnouncementFanOut
        // before every send; TenantId is carried for operator-audit readability only, never for the lookup.
        builder.Entity<TelegramAnnouncementDelivery>(b =>
        {
            b.ToTable("telegram_announcement_deliveries", "telegram");
            b.HasKey(x => x.OutboxMessageId);
            b.Property(x => x.OutboxMessageId).HasColumnName("outbox_message_id");
            b.Property(x => x.TenantId).HasColumnName("tenant_id");
            b.Property(x => x.AnnouncedAtUtc).HasColumnName("announced_at_utc");
        });
    }
}
