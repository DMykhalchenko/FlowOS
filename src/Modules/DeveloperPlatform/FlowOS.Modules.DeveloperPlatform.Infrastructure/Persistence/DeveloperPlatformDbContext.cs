// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.DeveloperPlatform.Infrastructure.Persistence;

public sealed class DeveloperPlatformDbContext : DbContext
{
    public DeveloperPlatformDbContext(DbContextOptions<DeveloperPlatformDbContext> options) : base(options) { }

    public DbSet<DeveloperAccount> DeveloperAccounts => Set<DeveloperAccount>();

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
    }
}
