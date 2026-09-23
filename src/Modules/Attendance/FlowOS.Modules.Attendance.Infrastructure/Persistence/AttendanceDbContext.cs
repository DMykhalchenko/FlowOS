// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Modules.Attendance.Infrastructure.Persistence;

public sealed class AttendanceDbContext : DbContext
{
    public AttendanceDbContext(DbContextOptions<AttendanceDbContext> options) : base(options) { }

    public DbSet<AttendanceRecord> AttendanceRecords => Set<AttendanceRecord>();
    public DbSet<ActOccurrence> ActOccurrences => Set<ActOccurrence>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);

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
            // #4639 — default(Guid) on rows written before this column existed (see the migration's
            // backfill); AttendanceMarked.Describe treats that as PersonalDataSubject.IsUnknown and the
            // projector drops it, rather than filing an empty-history entry for nobody.
            b.Property(r => r.ClientId)
             .HasConversion(id => id.Value, raw => new ClientId(raw))
             .HasColumnName("client_id");
            b.Property(r => r.Status).HasColumnName("status");
            b.Ignore(r => r.DomainEvents);

            b.HasIndex(nameof(AttendanceRecord.TenantId)).HasDatabaseName("ix_attendance_records_tenant_id");
            b.HasIndex(nameof(AttendanceRecord.TenantId), nameof(AttendanceRecord.BookingId))
             .IsUnique()
             .HasDatabaseName("uq_attendance_records_tenant_booking");
        });

        builder.Entity<ActOccurrence>(b =>
        {
            b.ToTable("act_occurrences", "attendance");
            b.HasKey(o => o.Id);
            b.Property(o => o.Id)
             .HasConversion(id => id.Value, raw => new ActOccurrenceId(raw))
             .HasColumnName("id");
            b.Property(o => o.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(o => o.SlotId)
             .HasConversion(id => id.Value, raw => new SlotId(raw))
             .HasColumnName("slot_id");
            b.Property(o => o.Discipline).HasColumnName("discipline").HasMaxLength(120);
            b.Property(o => o.Status).HasColumnName("status");
            b.Property(o => o.OpenedAt).HasColumnName("opened_at");
            b.Property(o => o.SealedAt).HasColumnName("sealed_at");
            // #3087 — backfilled for existing rows as opened_at (see the migration): those occurrences
            // were opened by a host at roster time, so opened_at is the closest thing to "the class was
            // over" that history holds. It is an approximation, and it only ever applies to rows written
            // before this column existed.
            b.Property(o => o.ExpectedEndAt).HasColumnName("expected_end_at");
            b.Ignore(o => o.DomainEvents);

            b.HasMany<ParticipantPart>(o => o.Parts)
             .WithOne()
             .HasForeignKey("OccurrenceId")
             .IsRequired()
             .OnDelete(DeleteBehavior.Cascade);
            b.Navigation(o => o.Parts).UsePropertyAccessMode(PropertyAccessMode.Field);

            b.OwnsMany(o => o.IssuedSignals, s =>
            {
                s.ToTable("occurrence_issued_signals", "attendance");
                s.WithOwner().HasForeignKey("occurrence_id");
                // Signaller/Subject here are always platform-rooted by construction: IssueTrustSignal
                // (DEC-057) rejects a surrogate subject before one could ever reach this table, and a
                // surrogate can never authenticate as a signaller (no platform account). Single-column,
                // like RecordedBy below — only ParticipantPart.Subject needs the Kind column.
                s.Property(x => x.Signaller)
                 .HasConversion(sub => sub.Opaque, raw => new TrustSubjectRef(TrustSubjectKind.PlatformActor, raw))
                 .HasColumnName("signaller");
                s.Property(x => x.Subject)
                 .HasConversion(sub => sub.Opaque, raw => new TrustSubjectRef(TrustSubjectKind.PlatformActor, raw))
                 .HasColumnName("subject");
                s.Property(x => x.EdgeKind).HasColumnName("edge_kind");
                s.Property(x => x.Sentiment).HasColumnName("sentiment");
                s.Property(x => x.IssuedAtUtc).HasColumnName("issued_at");

                // One signal per (signaller, subject, edge) — dedup enforced in the aggregate and at the DB.
                s.HasIndex("occurrence_id", nameof(IssuedTrustSignal.Signaller), nameof(IssuedTrustSignal.Subject), nameof(IssuedTrustSignal.EdgeKind))
                 .IsUnique()
                 .HasDatabaseName("uq_occurrence_issued_signal_edge");
            });
            b.Navigation(o => o.IssuedSignals).UsePropertyAccessMode(PropertyAccessMode.Field);

            // #4385 — the aggregate's durable memory of which (From, To, EdgeKind) triples have already
            // been offered to TrustLedger.AppendActEntry, so PendingLedgerEdges/ReconcileLedgerEligibilities
            // never retry a composed edge. Same shape as IssuedSignals above; no dedup index because the
            // aggregate itself is the only writer and PendingLedgerEdges already de-dupes by construction —
            // unlike IssuedTrustSignal, which a participant could otherwise submit twice from two requests.
            b.OwnsMany(o => o.ComposedLedgerEdges, c =>
            {
                c.ToTable("occurrence_composed_ledger_edges", "attendance");
                c.WithOwner().HasForeignKey("occurrence_id");
                // Always platform-rooted by construction — see the same note on IssuedSignals above:
                // a composed ledger edge only ever exists because ComputeEligibleEdges (DEC-057/058)
                // already excluded every surrogate part before an edge naming one could be raised.
                c.Property(x => x.From)
                 .HasConversion(sub => sub.Opaque, raw => new TrustSubjectRef(TrustSubjectKind.PlatformActor, raw))
                 .HasColumnName("from_subject");
                c.Property(x => x.To)
                 .HasConversion(sub => sub.Opaque, raw => new TrustSubjectRef(TrustSubjectKind.PlatformActor, raw))
                 .HasColumnName("to_subject");
                c.Property(x => x.EdgeKind).HasColumnName("edge_kind");
            });
            b.Navigation(o => o.ComposedLedgerEdges).UsePropertyAccessMode(PropertyAccessMode.Field);

            b.HasIndex(nameof(ActOccurrence.TenantId)).HasDatabaseName("ix_act_occurrences_tenant_id");
            b.HasIndex(nameof(ActOccurrence.TenantId), nameof(ActOccurrence.SlotId))
             .IsUnique()
             .HasDatabaseName("uq_act_occurrences_tenant_slot");
        });

        builder.Entity<ParticipantPart>(b =>
        {
            b.ToTable("occurrence_parts", "attendance");
            b.HasKey(p => p.Id);
            b.Property(p => p.Id)
             .HasConversion(id => id.Value, raw => new ParticipantPartId(raw))
             .HasColumnName("id");
            b.Property<ActOccurrenceId>("OccurrenceId")
             .HasConversion(id => id.Value, raw => new ActOccurrenceId(raw))
             .HasColumnName("occurrence_id");
            b.Property(p => p.Role).HasColumnName("role");
            b.Property(p => p.Fulfilment).HasColumnName("fulfilment");
            b.Property(p => p.CommitKind).HasColumnName("commit_kind");
            // DEC-057 — the ONE place a surrogate (non-platform-rooted) subject can actually be
            // persisted: an unlinked walk-in's ParticipantPart.Subject. Two columns, not one — a
            // discriminated (Kind, Guid), same shape and same reasoning as Payments' ClientId
            // (#4638): a platform actor and a tenant-scoped CRM client are independently-generated
            // Guids from incompatible identity spaces, and Kind is what says which one `subject`
            // names, so a reload can still tell a surrogate apart from a platform actor.
            b.ComplexProperty(p => p.Subject, sb =>
            {
                sb.IsRequired(false);
                sb.Property(s => s.Kind).HasColumnName("subject_kind").HasConversion<string>().HasMaxLength(32);
                sb.Property(s => s.Opaque).HasColumnName("subject");
            });
            // RecordedBy is always platform-rooted by construction — only an authenticated actor
            // (host, teacher, or the participant themselves) ever records a part; a surrogate has no
            // account to record anything with. Single-column, unlike Subject above.
            b.Property(p => p.RecordedBy)
             .HasConversion(
                 sub => sub.Opaque,
                 raw => new TrustSubjectRef(TrustSubjectKind.PlatformActor, raw))
             .HasColumnName("recorded_by");
            // #3088 — nullable: most parts have never been spoken for by their own subject, and "never
            // said" is a different fact from "said no". Collapsing them would make silence look like a
            // denial, which is exactly the confusion self-attestation exists to end.
            b.Property(p => p.SelfAttestedAt).HasColumnName("self_attested_at");
            // #3155 — provenance of a not-fulfilled part (nullable: null unless NotFulfilled). Stored as
            // the enum ordinal, like Fulfilment/CommitKind above; NonFulfilmentSource is append-only.
            b.Property(p => p.NonFulfilmentSource).HasColumnName("non_fulfilment_source");
            // #3088 — Evidence is DERIVED from RecordedBy + SelfAttestedAt. Ignored explicitly: EF maps
            // get-only properties by default, and a stored copy would be a second source of the same
            // truth — which drifts, and whose stored version always wins the argument. Its own doc-comment
            // promises it is never stored; this is what keeps that promise true.
            b.Ignore(p => p.Evidence);
        });
    }
}
