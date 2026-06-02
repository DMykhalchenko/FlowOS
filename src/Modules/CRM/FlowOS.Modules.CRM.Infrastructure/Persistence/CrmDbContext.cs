using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.CRM.Infrastructure.Persistence;

public sealed class CrmDbContext : DbContext
{
    public CrmDbContext(DbContextOptions<CrmDbContext> options) : base(options) { }

    public DbSet<Client> Clients => Set<Client>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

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
            b.Ignore(c => c.DomainEvents);

            b.HasIndex(nameof(Client.TenantId)).HasDatabaseName("ix_clients_tenant_id");
            b.HasIndex(nameof(Client.TenantId), nameof(Client.Email))
             .IsUnique()
             .HasDatabaseName("uq_clients_tenant_email");
        });
    }
}
