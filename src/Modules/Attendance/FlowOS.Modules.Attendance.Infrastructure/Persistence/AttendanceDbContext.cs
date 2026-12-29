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
            b.Property(o => o.TenantIdOrNull)
             .HasConversion(id => id!.Value.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(o => o.SlotId)
             .HasConversion(id => id.Value, raw => new SlotId(raw))
             .HasColumnName("slot_id");
            b.Property(o => o.Discipline).HasColumnName("discipline").HasMaxLength(120);
            // DEC-384 / #7345 — the practices of the class's parts, as a jsonb list; '[]' is "just Discipline" (every row before this column). Whole-list jsonb with a
            // value comparer, the shape Scheduling's Hall.DisciplinesWelcomed took: a converted collection without one is compared by reference.
            var practiced = b.Property(o => o.PracticedDisciplines)
             .HasColumnName("practiced_disciplines")
             .HasColumnType("jsonb")
             .HasConversion(
                 list => System.Text.Json.JsonSerializer.Serialize(list, (System.Text.Json.JsonSerializerOptions?)null),
                 json => System.Text.Json.JsonSerializer.Deserialize<string[]>(json, (System.Text.Json.JsonSerializerOptions?)null) ?? Array.Empty<string>())
             .HasDefaultValueSql("'[]'::jsonb");
            practiced.Metadata.SetValueComparer(new Microsoft.EntityFrameworkCore.ChangeTracking.ValueComparer<IReadOnlyList<string>>(
                (a, c) => a != null && c != null && a.SequenceEqual(c),
                v => v.Aggregate(0, (h, d) => HashCode.Combine(h, d.GetHashCode())),
                v => (IReadOnlyList<string>)v.ToList()));
            b.Property(o => o.Status).HasColumnName("status");
            b.Property(o => o.OpenedAt).HasColumnName("opened_at");
            b.Property(o => o.SealedAt).HasColumnName("sealed_at");
            // #3087 — backfilled for existing rows as opened_at (see the migration): those occurrences
            // were opened by a host at roster time, so opened_at is the closest thing to "the class was
            // over" that history holds. It is an approximation, and it only ever applies to rows written
            // before this column existed.
            b.Property(o => o.ExpectedEndAt).HasColumnName("expected_end_at");
            b.Property(o => o.AlarmHeldSinceUtc).HasColumnName("alarm_held_since_utc");
            b.Property(o => o.AlarmHeldTotal).HasColumnName("alarm_held_total").HasDefaultValue(TimeSpan.Zero);
            b.Property(o => o.AlarmLastReleasedAtUtc).HasColumnName("alarm_last_released_at_utc");
            // DEC-147 (#6362) — who conducts the class. Null for rows written before it existed and for a class
            // with no teacher with a platform account: both mean "the host conducts", which is what every
            // existing row did. Same "Kind:Guid" string encoding as ParticipantPart.Subject, for the reason
            // given there (a nullable TrustSubjectRef on the single-column conversion path).
            b.Property(o => o.Conductor)
             .HasConversion(
                 sub => sub.HasValue ? FormatSubject(sub.Value) : null,
                 raw => raw == null ? (TrustSubjectRef?)null : ParseSubject(raw))
             .HasColumnName("conductor")
             .HasMaxLength(64);
            // DEC-255 D21-K9 (#7428) — who led before the host moved the Teacher part; null while it never moved.
            b.Property(o => o.OriginalLeader)
             .HasConversion(
                 sub => sub.HasValue ? FormatSubject(sub.Value) : null,
                 raw => raw == null ? (TrustSubjectRef?)null : ParseSubject(raw))
             .HasColumnName("original_leader")
             .HasMaxLength(64);
            b.Ignore(o => o.DomainEvents);

            // #8652 — xmin-backed optimistic concurrency (same contract as SessionInterestRequest, #6234). Two writers
            // (the host's «Завершити» in two tabs, or the host and OccurrenceTimeoutService) load the same Open row and
            // each runs Seal against its own stale instance; without a row version both UPDATEs land and both batches
            // of events reach the outbox. The shadow property redirects EF's row-version check to Postgres's own `xmin`
            // (no real column), so the second SaveChanges throws instead — and because the outbox interceptor drains
            // inside that transaction, the loser's events never reach the outbox.
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();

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

            b.OwnsMany(o => o.FinishedReflections, f =>
            {
                f.ToTable("occurrence_finished_reflections", "attendance");
                f.WithOwner().HasForeignKey("occurrence_id");
                // Always platform-rooted: only a signed-in person can answer for themself (see the note on IssuedSignals).
                f.Property(x => x.Subject)
                 .HasConversion(sub => sub.Opaque, raw => new TrustSubjectRef(TrustSubjectKind.PlatformActor, raw))
                 .HasColumnName("subject");
                f.Property(x => x.FinishedAtUtc).HasColumnName("finished_at");
                f.HasIndex("occurrence_id", nameof(FinishedReflection.Subject))
                 .IsUnique()
                 .HasDatabaseName("uq_occurrence_finished_reflection_subject");
            });
            b.Navigation(o => o.FinishedReflections).UsePropertyAccessMode(PropertyAccessMode.Field);

            b.HasIndex(nameof(ActOccurrence.TenantIdOrNull)).HasDatabaseName("ix_act_occurrences_tenant_id");
            // DEC-364 — a unique index treats NULLs as distinct, so for a studio-less class a second sweep or a redelivery would open a second
            // occurrence for the same slot. NULLS NOT DISTINCT makes the pair (NULL, slot) unique too (the second use after ActionItem).
            // #7347 / DEC-385 — a class moved after an alarm closes its occurrence as Moved (4) and opens a NEW one at the new time, so the key ignores the closed one.
            b.HasIndex(nameof(ActOccurrence.TenantIdOrNull), nameof(ActOccurrence.SlotId))
             .IsUnique()
             .AreNullsDistinct(false)
             .HasFilter("status <> 4")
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
            // persisted: an unlinked walk-in's ParticipantPart.Subject. Encoded as a single
            // "Kind:Guid" string column, not EF's ComplexProperty — a nullable complex property
            // whose member carries its own HasConversion hit a KeyNotFoundException in the InMemory
            // provider's query shaper (InMemoryShapedQueryCompilingExpressionVisitor), reproducible
            // only under full-suite concurrent test execution, never in isolation — a race in that
            // newer materialization path, not a real Postgres defect (the Npgsql-backed migration
            // built and applied cleanly). A converted string keeps this on the exact same
            // single-column-conversion machinery already proven stable for RecordedBy/Signaller/
            // From/To below, and still tells a surrogate apart from a platform actor on reload.
            b.Property(p => p.Subject)
             .HasConversion(
                 sub => sub.HasValue ? FormatSubject(sub.Value) : null,
                 raw => raw == null ? (TrustSubjectRef?)null : ParseSubject(raw))
             .HasColumnName("subject")
             .HasMaxLength(64);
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
            // DEC-148 rule 2 — nullable: every existing part, and every part that was never a paid walk-in,
            // reads as "no own payment", which is what it was.
            b.Property(p => p.OwnPaymentSettledAt).HasColumnName("own_payment_settled_at");
            b.Property(p => p.OwnPaymentRequestedAt).HasColumnName("own_payment_requested_at");
            // #6398 — nullable: null for every Booked part (that membership lives on Booking.MembershipId
            // instead) and for a walk-in nothing covers. Read once at admission by AttachConfirmedWalkIn,
            // never re-resolved — see the property's own doc-comment.
            b.Property(p => p.MembershipId).HasColumnName("membership_id");
            // #3088 — Evidence is DERIVED from RecordedBy + SelfAttestedAt. Ignored explicitly: EF maps
            // get-only properties by default, and a stored copy would be a second source of the same
            // truth — which drifts, and whose stored version always wins the argument. Its own doc-comment
            // promises it is never stored; this is what keeps that promise true.
            b.Ignore(p => p.Evidence);
        });
    }

    // DEC-057 — the "Kind:Guid" encoding ParticipantPart.Subject's conversion above uses. Kept as
    // plain string formatting/parsing (not JSON, not a converter type) to match the single-column
    // pattern every other TrustSubjectRef slot in this file already uses.
    private static string FormatSubject(TrustSubjectRef subject) => $"{subject.Kind}:{subject.Opaque:D}";

    private static TrustSubjectRef ParseSubject(string raw)
    {
        var separator = raw.IndexOf(':');
        var kind = Enum.Parse<TrustSubjectKind>(raw[..separator]);
        var opaque = Guid.Parse(raw[(separator + 1)..]);
        return new TrustSubjectRef(kind, opaque);
    }
}
