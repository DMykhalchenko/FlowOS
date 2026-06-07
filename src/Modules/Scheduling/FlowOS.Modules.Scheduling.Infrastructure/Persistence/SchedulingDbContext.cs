using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence;

public sealed class SchedulingDbContext : DbContext
{
    public SchedulingDbContext(DbContextOptions<SchedulingDbContext> options) : base(options) { }

    public DbSet<ScheduleSlot> ScheduleSlots => Set<ScheduleSlot>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<ScheduleSlot>(b =>
        {
            b.ToTable("schedule_slots", "scheduling");
            b.HasKey(s => s.Id);
            b.Property(s => s.Id)
             .HasConversion(id => id.Value, raw => new ScheduleSlotId(raw))
             .HasColumnName("id");
            b.Property(s => s.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(s => s.Title).HasColumnName("title").HasMaxLength(120);
            b.Property(s => s.Status).HasColumnName("status");
            b.Property(s => s.Capacity).HasColumnName("capacity");

            b.ComplexProperty(s => s.TimeRange, tr =>
            {
                tr.Property(t => t.StartUtc).HasColumnName("start_utc");
                tr.Property(t => t.EndUtc).HasColumnName("end_utc");
            });

            b.Ignore(s => s.DomainEvents);

            b.HasIndex(nameof(ScheduleSlot.TenantId)).HasDatabaseName("ix_schedule_slots_tenant_id");
        });
    }
}
