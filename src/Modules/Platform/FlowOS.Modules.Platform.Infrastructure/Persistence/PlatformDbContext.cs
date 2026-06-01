using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Persistence;

public sealed class PlatformDbContext : IdentityDbContext<FlowOSUser, FlowOSRole, Guid>
{
    public PlatformDbContext(DbContextOptions<PlatformDbContext> options) : base(options) { }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.UseOpenIddict();

        builder.Entity<FlowOSUser>(b =>
        {
            b.Property(u => u.TenantId)
             .HasConversion(
                 id => id == null ? (Guid?)null : id.Value.Value,
                 raw => raw == null ? (TenantId?)null : new TenantId(raw.Value))
             .HasColumnName("tenant_id");
        });
    }
}
