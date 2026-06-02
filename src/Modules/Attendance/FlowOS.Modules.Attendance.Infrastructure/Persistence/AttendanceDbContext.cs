using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Attendance.Infrastructure.Persistence;

public sealed class AttendanceDbContext : DbContext
{
    public AttendanceDbContext(DbContextOptions<AttendanceDbContext> options) : base(options) { }

    public DbSet<AttendanceRecord> AttendanceRecords => Set<AttendanceRecord>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<AttendanceRecord>(b =>
        {
            b.ToTable("attendance_records", "attendance");
            b.HasKey(r => r.Id);
            b.Property(r => r.Id)
             .HasConversion(id => id.Value, raw => new AttendanceId(raw))
             .HasColumnName("id");
            b.Property(r => r.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(r => r.BookingId)
             .HasConversion(id => id.Value, raw => new BookingId(raw))
             .HasColumnName("booking_id");
            b.Property(r => r.Status).HasColumnName("status");
            b.Ignore(r => r.DomainEvents);

            b.HasIndex(nameof(AttendanceRecord.TenantId)).HasDatabaseName("ix_attendance_records_tenant_id");
            b.HasIndex(nameof(AttendanceRecord.TenantId), nameof(AttendanceRecord.BookingId))
             .IsUnique()
             .HasDatabaseName("uq_attendance_records_tenant_booking");
        });
    }
}
