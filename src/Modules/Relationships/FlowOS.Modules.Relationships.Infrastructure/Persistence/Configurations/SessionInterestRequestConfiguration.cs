// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Configurations;

internal sealed class SessionInterestRequestConfiguration : IEntityTypeConfiguration<SessionInterestRequest>
{
    // Named so EfSessionInterestRequestRepository can recognise ITS violation and no other (INV-REL-008).
    internal const string OpenWindowUniqueIndex = "ux_session_interest_requests_open_window";

    public void Configure(EntityTypeBuilder<SessionInterestRequest> b)
    {
        b.ToTable("session_interest_requests", "relationships");
        b.HasKey(e => e.Id);

        b.Property(e => e.Id)
         .HasConversion(id => id.Value, raw => SessionInterestRequestId.From(raw))
         .HasColumnName("id");

        b.Property(e => e.StudentId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("student_actor_id");

        // Both nullable since #12147 layer 2b: an open request («Усім викладачам») has no addressee and no date. EF applies a
        // converter of T to a T? property and leaves null as NULL.
        b.Property(e => e.PractitionerId)
         .HasConversion(new ValueConverter<PlatformActorId, Guid>(id => id.Value, raw => new PlatformActorId(raw)))
         .HasColumnName("practitioner_actor_id");

        b.Property(e => e.Window)
         .HasConversion(new ValueConverter<RequestedWindow, DateTimeOffset>(w => w.StartsAt, raw => new RequestedWindow(raw)))
         .HasColumnName("window_starts_at");

        // A STRING, like Status below — and the default is what a row written before #6768 reads as.
        b.Property(e => e.Format)
         .HasConversion<string>()
         .HasMaxLength(16)
         .HasDefaultValue(SessionInterestRequest.DefaultFormat)
         .HasSentinel(default(SessionFormat)) // SessionFormat starts at 1, so 0 is never a stored value (#13305)
         .HasColumnName("format");

        b.Property(e => e.Note).HasMaxLength(SessionInterestRequest.MaxNoteLength).HasColumnName("note");
        b.Property(e => e.StudioHintId).HasColumnName("studio_hint_id");
        b.Property(e => e.Discipline).HasMaxLength(SessionInterestRequest.MaxDisciplineLength).HasColumnName("discipline");
        b.Property(e => e.LinkedSessionId).HasColumnName("linked_session_id");

        // «Коли» / «Де» / «Рівень» of the one «Шукаю» shape (#12147 layer 2a). The day and part sets are stored as their
        // NUMBERS (flag enums with explicit bits); the level as a STRING, like Format.
        b.Property(e => e.WhenDays).HasConversion<int>().HasColumnName("when_days");
        b.Property(e => e.WhenParts).HasConversion<int>().HasColumnName("when_parts");
        b.Property(e => e.WhenTime).HasColumnName("when_time");
        b.Property(e => e.PlaceCitySlug).HasMaxLength(64).HasColumnName("place_city");
        b.Property(e => e.PlaceDistrictSlug).HasMaxLength(64).HasColumnName("place_district");
        b.Property(e => e.Level).HasConversion<string>().HasMaxLength(16).HasColumnName("level");
        b.Property(e => e.ExpiresAtUtc).HasColumnName("expires_at");

        // A STRING, stated here so nobody has to infer it: the enum's numbers carry no storage meaning, and
        // the partial index below filters on the literal.
        b.Property(e => e.Status)
         .HasConversion<string>()
         .HasMaxLength(16)
         .HasColumnName("status");

        b.Property(e => e.RequestedAtUtc).HasColumnName("requested_at");
        b.Property(e => e.ResolvedAtUtc).HasColumnName("resolved_at");
        b.Property(e => e.AcknowledgedAtUtc).HasColumnName("acknowledged_at");

        // #6234 — xmin-backed optimistic concurrency (same contract as Payment, #5064). The expiry sweep and a
        // practitioner's Acknowledge can load the SAME Open row in separate scopes and both commit; the
        // aggregate's own EnsureOpen guard runs against each writer's stale instance and closes nothing. The
        // shadow property redirects EF's row-version tracking to Postgres's own `xmin` system column (no real
        // column exists), so the SECOND writer's SaveChanges throws instead of overwriting the first — and
        // because the outbox interceptor drains inside the same transaction, the loser's event never
        // reaches the outbox either.
        b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();

        // INV-REL-008 — at most one OPEN request per (student, practitioner, window). Partial, so a withdrawn
        // or declined request does not stop the student asking for the same time again.
        b.HasIndex(nameof(SessionInterestRequest.StudentId), nameof(SessionInterestRequest.PractitionerId), nameof(SessionInterestRequest.Window))
         .IsUnique()
         .HasFilter($"status = '{nameof(RequestStatus.Open)}'")
         .HasDatabaseName(OpenWindowUniqueIndex);

        b.HasIndex(nameof(SessionInterestRequest.PractitionerId), nameof(SessionInterestRequest.Status))
         .HasDatabaseName("ix_session_interest_requests_practitioner_status");

        b.Ignore(e => e.When);
        b.Ignore(e => e.Place);
        b.Ignore(e => e.ActorId);
        b.Ignore(e => e.DomainEvents);
    }
}
