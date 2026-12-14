// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;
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
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.Ignore(a => a.DomainEvents);
            b.HasIndex(a => a.DeveloperId).HasDatabaseName("ix_app_registrations_developer");
            b.HasOne<DeveloperAccount>().WithMany().HasForeignKey(a => a.DeveloperId).OnDelete(DeleteBehavior.Restrict);
            b.HasMany(a => a.Versions).WithOne().HasForeignKey(v => v.AppId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(a => a.Versions).UsePropertyAccessMode(PropertyAccessMode.Field);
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
