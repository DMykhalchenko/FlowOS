// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.DeveloperPlatform.Domain.Access;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;
using FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;
using FlowOS.Modules.DeveloperPlatform.Domain.Webhooks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FlowOS.Modules.DeveloperPlatform.Infrastructure.Persistence;

public sealed class DeveloperPlatformDbContext : DbContext
{
    public DeveloperPlatformDbContext(DbContextOptions<DeveloperPlatformDbContext> options) : base(options) { }

    public DbSet<DeveloperAccount> DeveloperAccounts => Set<DeveloperAccount>();

    public DbSet<AppRegistration> AppRegistrations => Set<AppRegistration>();

    public DbSet<TenantAppInstallation> TenantAppInstallations => Set<TenantAppInstallation>();

    public DbSet<WebhookDelivery> WebhookDeliveries => Set<WebhookDelivery>();

    public DbSet<AppMisconductReport> AppMisconductReports => Set<AppMisconductReport>();

    public DbSet<AppMisconductResponse> AppMisconductResponses => Set<AppMisconductResponse>();

    public DbSet<AppMisconductReviewOutcome> AppMisconductReviewOutcomes => Set<AppMisconductReviewOutcome>();

    public DbSet<AuthorizationCode> AuthorizationCodes => Set<AuthorizationCode>();

    public DbSet<ApiToken> ApiTokens => Set<ApiToken>();

    // ADR-0028 §5: revoking an installation removes its tokens and codes in the same commit, whoever revoked it.
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        var revoked = ChangeTracker.Entries<TenantAppInstallation>()
            .Where(e => e.State == EntityState.Modified && e.Entity.RevokedAt is not null && e.Property(i => i.RevokedAt).IsModified)
            .Select(e => e.Entity.Id)
            .ToList();
        foreach (var id in revoked)
        {
            ApiTokens.RemoveRange(await ApiTokens.Where(t => t.InstallationId == id).OrderBy(t => t.ExpiresAt).ToListAsync(cancellationToken).ConfigureAwait(false));
            AuthorizationCodes.RemoveRange(await AuthorizationCodes.Where(c => c.InstallationId == id).OrderBy(c => c.ExpiresAt).ToListAsync(cancellationToken).ConfigureAwait(false));
        }

        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken).ConfigureAwait(false);
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.AddOutbox(ownsMigration: false);

        builder.Entity<DeveloperAccount>(b =>
        {
            b.ToTable("developer_accounts", "developer_platform");
            b.HasKey(a => a.Id);
            b.Property(a => a.Id)
             .HasConversion(id => id.Value, raw => new DeveloperAccountId(raw))
             .HasColumnName("id");
            b.Property(a => a.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(a => a.DisplayName).HasColumnName("display_name").HasMaxLength(DeveloperAccount.DisplayNameMaxLength);
            b.Property(a => a.RegisteredAt).HasColumnName("registered_at");
            b.Property(a => a.VerifiedAt).HasColumnName("verified_at");
            b.Property(a => a.SuspendedAt).HasColumnName("suspended_at");
            b.Property(a => a.SuspensionKind).HasColumnName("suspension_kind").HasConversion<string>().HasMaxLength(16);
            b.Property(a => a.SuspensionReason).HasColumnName("suspension_reason").HasMaxLength(DeveloperAccount.ReasonMaxLength);
            b.Property(a => a.SuspendedByOperatorId)
             .HasConversion(id => id!.Value.Value, raw => new PlatformActorId(raw))
             .HasColumnName("suspended_by_operator_id");
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.Ignore(a => a.IsSuspended);
            b.Ignore(a => a.IsVerified);
            b.Ignore(a => a.DomainEvents);

            b.HasIndex(a => a.ActorId).IsUnique().HasDatabaseName("ux_developer_accounts_actor");
        });

        builder.Entity<AppRegistration>(b =>
        {
            b.ToTable("app_registrations", "developer_platform");
            b.HasKey(a => a.Id);
            b.Property(a => a.Id)
             .HasConversion(id => id.Value, raw => new AppRegistrationId(raw))
             .HasColumnName("id");
            b.Property(a => a.DeveloperId)
             .HasConversion(id => id.Value, raw => new DeveloperAccountId(raw))
             .HasColumnName("developer_id");
            b.Property(a => a.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(a => a.Name).HasColumnName("name").HasMaxLength(AppRegistration.NameMaxLength);
            b.Property(a => a.Visibility).HasColumnName("visibility").HasConversion<string>().HasMaxLength(16);
            b.Property(a => a.RegisteredAt).HasColumnName("registered_at");
            b.Property(a => a.UpdatedAt).HasColumnName("updated_at");
            b.Property(a => a.RedirectUri).HasColumnName("redirect_uri").HasMaxLength(AppRegistration.WebhookUrlMaxLength);
            b.Property(a => a.HeldAt).HasColumnName("held_at");
            b.Property(a => a.WebhookUrl).HasColumnName("webhook_url").HasMaxLength(AppRegistration.WebhookUrlMaxLength);
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.Ignore(a => a.DomainEvents);
            b.HasIndex(a => a.DeveloperId).HasDatabaseName("ix_app_registrations_developer");
            b.HasOne<DeveloperAccount>().WithMany().HasForeignKey(a => a.DeveloperId).OnDelete(DeleteBehavior.Restrict);
            b.HasMany(a => a.Versions).WithOne().HasForeignKey(v => v.AppId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(a => a.Versions).UsePropertyAccessMode(PropertyAccessMode.Field);
            b.HasMany(a => a.Secrets).WithOne().HasForeignKey(s => s.AppId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(a => a.Secrets).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        builder.Entity<AppVersion>(b =>
        {
            b.ToTable("app_versions", "developer_platform");
            b.HasKey(v => new { v.AppId, v.Number });
            b.Property(v => v.AppId)
             .HasConversion(id => id.Value, raw => new AppRegistrationId(raw))
             .HasColumnName("app_id");
            b.Property(v => v.Number).HasColumnName("number").ValueGeneratedNever();
            b.Property(v => v.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(16);
            b.Property(v => v.SubmittedAt).HasColumnName("submitted_at");
            b.Property(v => v.DecidedAt).HasColumnName("decided_at");
            b.Property(v => v.DeprecatedAt).HasColumnName("deprecated_at");
            b.Property(v => v.RejectionReason).HasColumnName("rejection_reason").HasMaxLength(AppRegistration.ReasonMaxLength);
            b.Ignore(v => v.Scopes);
            MapScopes(b.Property<List<AppScope>>("_scopes"));
        });

        builder.Entity<TenantAppInstallation>(b =>
        {
            b.ToTable("tenant_app_installations", "developer_platform");
            b.HasKey(i => i.Id);
            b.Property(i => i.Id)
             .HasConversion(id => id.Value, raw => new AppInstallationId(raw))
             .HasColumnName("id");
            b.Property(i => i.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(i => i.AppId)
             .HasConversion(id => id.Value, raw => new AppRegistrationId(raw))
             .HasColumnName("app_id");
            b.Property(i => i.VersionNumber).HasColumnName("version_number");
            b.Property(i => i.InstalledAt).HasColumnName("installed_at");
            b.Property(i => i.ConsentedAt).HasColumnName("consented_at");
            b.Property(i => i.RevokedAt).HasColumnName("revoked_at");
            b.Property(i => i.RevocationKind).HasColumnName("revocation_kind").HasConversion<string>().HasMaxLength(16);
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.Ignore(i => i.IsLive);
            b.Ignore(i => i.Scopes);
            b.Ignore(i => i.DomainEvents);
            MapScopes(b.Property<List<AppScope>>("_scopes"));
            b.HasIndex(i => new { i.TenantId, i.AppId }).IsUnique().HasFilter("revoked_at IS NULL")
             .HasDatabaseName("ux_tenant_app_installations_live");
            b.HasIndex(i => i.AppId).HasDatabaseName("ix_tenant_app_installations_app");
            b.HasOne<AppRegistration>().WithMany().HasForeignKey(i => i.AppId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<AppMisconductReport>(b =>
        {
            b.ToTable("app_misconduct_reports", "developer_platform");
            b.HasKey(r => r.Id);
            b.Property(r => r.Id)
             .HasConversion(id => id.Value, raw => new AppMisconductReportId(raw))
             .HasColumnName("id");
            b.Property(r => r.AppId)
             .HasConversion(id => id.Value, raw => new AppRegistrationId(raw))
             .HasColumnName("app_id");
            b.Property(r => r.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(r => r.FiledByStudioId).HasColumnName("filed_by_studio_id");
            b.Property(r => r.Category).HasColumnName("category").HasConversion<string>().HasMaxLength(16);
            b.Property(r => r.Description).HasColumnName("description").HasMaxLength(AppMisconductReport.DescriptionMaxLength);
            b.Property(r => r.FiledAt).HasColumnName("filed_at");
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.Ignore(r => r.DomainEvents);
            b.HasIndex(r => r.AppId).HasDatabaseName("ix_app_misconduct_reports_app");
            b.HasOne<AppRegistration>().WithMany().HasForeignKey(r => r.AppId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<AppMisconductResponse>(b =>
        {
            b.ToTable("app_misconduct_responses", "developer_platform");
            b.HasKey(r => r.Id);
            b.Property(r => r.Id)
             .HasConversion(id => id.Value, raw => new AppMisconductResponseId(raw))
             .HasColumnName("id");
            b.Property(r => r.ReportId)
             .HasConversion(id => id.Value, raw => new AppMisconductReportId(raw))
             .HasColumnName("report_id");
            b.Property(r => r.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(r => r.Text).HasColumnName("text").HasMaxLength(AppMisconductResponse.TextMaxLength);
            b.Property(r => r.RespondedAt).HasColumnName("responded_at");
            b.HasIndex(r => r.ReportId).HasDatabaseName("ix_app_misconduct_responses_report");
            b.HasOne<AppMisconductReport>().WithMany().HasForeignKey(r => r.ReportId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<AppMisconductReviewOutcome>(b =>
        {
            b.ToTable("app_misconduct_review_outcomes", "developer_platform");
            b.HasKey(o => o.Id);
            b.Property(o => o.Id)
             .HasConversion(id => id.Value, raw => new AppMisconductOutcomeId(raw))
             .HasColumnName("id");
            b.Property(o => o.AppId)
             .HasConversion(id => id.Value, raw => new AppRegistrationId(raw))
             .HasColumnName("app_id");
            b.Property(o => o.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(o => o.Decision).HasColumnName("decision").HasConversion<string>().HasMaxLength(16);
            b.Property(o => o.Note).HasColumnName("note").HasMaxLength(AppMisconductReviewOutcome.NoteMaxLength);
            b.Property(o => o.DecidedAt).HasColumnName("decided_at");
            b.PrimitiveCollection<List<Guid>>("_reportIds").HasColumnName("report_ids");
            b.Ignore(o => o.ReportIds);
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.Ignore(o => o.DomainEvents);
            b.HasIndex(o => o.AppId).HasDatabaseName("ix_app_misconduct_review_outcomes_app");
            b.HasOne<AppRegistration>().WithMany().HasForeignKey(o => o.AppId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<AppClientSecret>(b =>
        {
            b.ToTable("app_client_secrets", "developer_platform");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasConversion(id => id.Value, raw => new AppClientSecretId(raw)).ValueGeneratedNever().HasColumnName("id");
            b.Property(x => x.AppId).HasConversion(id => id.Value, raw => new AppRegistrationId(raw)).HasColumnName("app_id");
            b.Property(x => x.Hash).HasMaxLength(OpaqueSecret.HashLength).HasColumnName("hash");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.RetiredAt).HasColumnName("retired_at");
        });

        builder.Entity<AuthorizationCode>(b =>
        {
            b.ToTable("authorization_codes", "developer_platform");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasConversion(id => id.Value, raw => new AuthorizationCodeId(raw)).HasColumnName("id");
            b.Property(x => x.TenantId).HasConversion(id => id.Value, raw => new TenantId(raw)).HasColumnName("tenant_id");
            b.Property(x => x.AppId).HasConversion(id => id.Value, raw => new AppRegistrationId(raw)).HasColumnName("app_id");
            b.Property(x => x.InstallationId).HasConversion(id => id.Value, raw => new AppInstallationId(raw)).HasColumnName("installation_id");
            b.Property(x => x.Hash).HasMaxLength(OpaqueSecret.HashLength).HasColumnName("hash");
            b.Property(x => x.CodeChallenge).HasMaxLength(AuthorizationCode.ChallengeLength).HasColumnName("code_challenge");
            b.Property(x => x.RedirectUri).HasMaxLength(AppRegistration.WebhookUrlMaxLength).HasColumnName("redirect_uri");
            b.Property(x => x.ExpiresAt).HasColumnName("expires_at");
            b.Property(x => x.UsedAt).HasColumnName("used_at");
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.HasIndex(x => x.Hash).IsUnique().HasDatabaseName("ux_authorization_codes_hash");
            b.HasIndex(x => x.InstallationId).HasDatabaseName("ix_authorization_codes_installation");
            b.HasOne<TenantAppInstallation>().WithMany().HasForeignKey(x => x.InstallationId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ApiToken>(b =>
        {
            b.ToTable("api_tokens", "developer_platform");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasConversion(id => id.Value, raw => new ApiTokenId(raw)).HasColumnName("id");
            b.Property(x => x.TenantId).HasConversion(id => id.Value, raw => new TenantId(raw)).HasColumnName("tenant_id");
            b.Property(x => x.AppId).HasConversion(id => id.Value, raw => new AppRegistrationId(raw)).HasColumnName("app_id");
            b.Property(x => x.InstallationId).HasConversion(id => id.Value, raw => new AppInstallationId(raw)).HasColumnName("installation_id");
            b.Property(x => x.FamilyId).HasColumnName("family_id");
            b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(8).HasColumnName("kind");
            b.Property(x => x.Hash).HasMaxLength(OpaqueSecret.HashLength).HasColumnName("hash");
            b.Property(x => x.ExpiresAt).HasColumnName("expires_at");
            b.Property(x => x.RotatedAt).HasColumnName("rotated_at");
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.Ignore(x => x.DomainEvents);
            b.HasIndex(x => x.Hash).IsUnique().HasDatabaseName("ux_api_tokens_hash");
            b.HasIndex(x => x.InstallationId).HasDatabaseName("ix_api_tokens_installation");
            b.HasOne<TenantAppInstallation>().WithMany().HasForeignKey(x => x.InstallationId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<WebhookDelivery>(b =>
        {
            b.ToTable("webhook_deliveries", "developer_platform");
            b.HasKey(d => d.Id);
            b.Property(d => d.Id)
             .HasConversion(id => id.Value, raw => new WebhookDeliveryId(raw))
             .HasColumnName("id");
            b.Property(d => d.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(d => d.InstallationId)
             .HasConversion(id => id.Value, raw => new AppInstallationId(raw))
             .HasColumnName("installation_id");
            b.Property(d => d.Scope).HasColumnName("scope").HasConversion<string>().HasMaxLength(24);
            b.Property(d => d.SourceMessageId).HasColumnName("source_message_id");
            b.Property(d => d.EventName).HasColumnName("event_name").HasMaxLength(64);
            b.Property(d => d.Body).HasColumnName("body");
            b.Property(d => d.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(16);
            b.Property(d => d.Attempts).HasColumnName("attempts");
            b.Property(d => d.CreatedAt).HasColumnName("created_at");
            b.Property(d => d.NextAttemptAt).HasColumnName("next_attempt_at");
            b.Property(d => d.FinishedAt).HasColumnName("finished_at");
            b.Property(d => d.LastError).HasColumnName("last_error").HasMaxLength(WebhookDelivery.ErrorMaxLength);
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.Ignore(d => d.DomainEvents);
            b.HasIndex(d => new { d.InstallationId, d.SourceMessageId }).IsUnique()
             .HasDatabaseName("ux_webhook_deliveries_installation_message");
            b.HasIndex(d => d.NextAttemptAt).HasFilter("status = 'Pending'").HasDatabaseName("ix_webhook_deliveries_due");
            b.HasOne<TenantAppInstallation>().WithMany().HasForeignKey(d => d.InstallationId).OnDelete(DeleteBehavior.Restrict);
        });
    }

    // Names, not numbers: the list stays readable and an enum member may be renamed only with a data migration.
    private static void MapScopes(PropertyBuilder<List<AppScope>> property) =>
        property
            .HasColumnName("scopes")
            .HasConversion(
                scopes => string.Join(',', scopes),
                raw => raw.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Enum.Parse<AppScope>).ToList(),
                new ValueComparer<List<AppScope>>(
                    (left, right) => left!.SequenceEqual(right!),
                    scopes => scopes.Aggregate(0, (hash, scope) => HashCode.Combine(hash, scope)),
                    scopes => scopes.ToList()));
}
