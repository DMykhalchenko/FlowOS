// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using System.Text.Json;
using HallId = FlowOS.Modules.Scheduling.Domain.ValueObjects.HallId;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence;

public sealed class SchedulingDbContext : DbContext
{
    private static readonly JsonSerializerOptions GeoJsonOptions = new();

    public SchedulingDbContext(DbContextOptions<SchedulingDbContext> options) : base(options) { }

    public DbSet<ScheduleSlot> ScheduleSlots => Set<ScheduleSlot>();
    public DbSet<StudioInstructor> StudioInstructors => Set<StudioInstructor>();
    public DbSet<RecurringSchedule> RecurringSchedules => Set<RecurringSchedule>();
    public DbSet<Hall> Halls => Set<Hall>();
    public DbSet<PractitionerAvailability> PractitionerAvailabilities => Set<PractitionerAvailability>();
    public DbSet<LeasedHostGrant> LeasedHostGrants => Set<LeasedHostGrant>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);

        builder.Entity<ScheduleSlot>(b =>
        {
            // #6978 — defence in depth under INV-SCH-008/009/010: the aggregate already refuses these shapes,
            // the constraints keep a hand-written UPDATE from producing a link-less online class or an
            // online class with a hall.
            b.ToTable("schedule_slots", "scheduling", t =>
            {
                t.HasCheckConstraint("ck_schedule_slots_online_link", "(format = 'Online') = (meeting_link IS NOT NULL)");
                t.HasCheckConstraint("ck_schedule_slots_online_no_hall", "format <> 'Online' OR hall_id IS NULL");
            });
            b.HasKey(s => s.Id);
            b.Property(s => s.Id)
             .HasConversion(id => id.Value, raw => new ScheduleSlotId(raw))
             .HasColumnName("id");
            // #4952/DEC-109 — nullable: a venue-less slot has no tenant at all.
            b.Property(s => s.TenantId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new TenantId(raw.Value) : (TenantId?)null)
             .HasColumnName("tenant_id");
            b.Property(s => s.Title).HasColumnName("title").HasMaxLength(120);
            b.Property(s => s.Status).HasColumnName("status");
            b.Property(s => s.Capacity).HasColumnName("capacity");
            b.Property(s => s.InstructorId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new StudioInstructorId(raw.Value) : (StudioInstructorId?)null)
             .HasColumnName("instructor_id");
            b.Property(s => s.RecurrenceGroupId).HasColumnName("recurrence_group_id");
            // #2534/#4952 — a tenant-owned slot usually has a space; a venue-less (DEC-107/DEC-109) or
            // off-site slot has none.
            b.Property(s => s.HallId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new HallId(raw.Value) : (HallId?)null)
             .HasColumnName("hall_id");
            // DEC-109/#4952 — optional GPS point for a street/outdoor/pop-up slot. Same JSON-column shape
            // as HostFacet's own GeoCoordinates? mapping (Practitioner module) — the pair-or-nothing
            // constraint already lives in the VO's own construction, not in a second column pair here.
            b.Property(s => s.GeoLocation)
             .HasConversion(
                 v => v.HasValue ? JsonSerializer.Serialize(v.Value, GeoJsonOptions) : null,
                 s => string.IsNullOrEmpty(s) ? default(FlowOS.BuildingBlocks.Domain.Geo.GeoCoordinates?) : JsonSerializer.Deserialize<FlowOS.BuildingBlocks.Domain.Geo.GeoCoordinates>(s, GeoJsonOptions))
             .HasColumnName("geo_location")
             .HasColumnType("jsonb")
             .IsRequired(false);
            b.Property(s => s.GeoLocation)
             .Metadata.SetValueComparer(new ValueComparer<FlowOS.BuildingBlocks.Domain.Geo.GeoCoordinates?>(
                 (a, b2) => a.Equals(b2),
                 v => v.HasValue ? v.Value.GetHashCode() : 0,
                 v => v));
            b.Property(s => s.Location).HasColumnName("location").HasMaxLength(200);
            b.Property(s => s.Discipline).HasColumnName("discipline").HasMaxLength(120);
            b.Property(s => s.PriceKopecks).HasColumnName("price_kopecks");
            b.Property(s => s.Description).HasColumnName("description").HasMaxLength(2000);
            b.Property(s => s.CoverImageUrl).HasColumnName("cover_image_url").HasMaxLength(2048);
            // #3330 — persisted as a STRING, not ordinal: three values with no lifecycle ordering, so a
            // string sidesteps the append-only-enum renumbering trap entirely (AGENTS.md, #3087).
            b.Property(s => s.EventType).HasColumnName("event_type").HasConversion<string>().HasMaxLength(32);
            b.Property(s => s.IncludeInPublicFeed).HasColumnName("include_in_public_feed").HasDefaultValue(true);
            b.Property(s => s.ByInvitation).HasColumnName("by_invitation").HasDefaultValue(false);
            // #6978 / DEC-163 — a STRING, not ordinal, so the column has no renumbering trap (the OUTBOX
            // still serialises the enum by ordinal; ClassFormat pins its numbers for that). Existing rows
            // are all in-person, which is the default the migration backfills.
            b.Property(s => s.Format).HasColumnName("format").HasConversion<string>().HasMaxLength(16)
             .HasDefaultValue(ClassFormat.InPerson);
            b.Property(s => s.MeetingLink)
             .HasConversion(
                 v => v.HasValue ? v.Value.Value : null,
                 s => string.IsNullOrEmpty(s) ? default(MeetingLink?) : MeetingLink.Create(s))
             .HasColumnName("meeting_link")
             .HasMaxLength(MeetingLink.MaxLength)
             .IsRequired(false);
            // TRC-ICAL-FEED-001 (#4405) — LAST-MODIFIED/SEQUENCE source for the public iCal feed.
            b.Property(s => s.UpdatedAt).HasColumnName("updated_at");
            b.Property(s => s.Sequence).HasColumnName("sequence").HasDefaultValue(0);

            b.ComplexProperty(s => s.TimeRange, tr =>
            {
                tr.Property(t => t.StartUtc).HasColumnName("start_utc");
                tr.Property(t => t.EndUtc).HasColumnName("end_utc");
            });

            // DEC-094 rule 1 (#4543) — WHO owns the event, stored as an opaque (kind, id) rather than a
            // foreign key: SlotOwnerKind.Practitioner keys a PlatformActorId, which lives in another
            // DbContext this one must never join to. Kind is a STRING for the reason EventType is
            // (#3330): an ordinal enum is append-only and a reorder silently relabels stored rows.
            b.ComplexProperty(s => s.Owner, o =>
            {
                o.Property(x => x.Kind).HasColumnName("owner_kind").HasConversion<string>().HasMaxLength(32);
                o.Property(x => x.Id).HasColumnName("owner_id");
            });

            b.Ignore(s => s.DomainEvents);

            b.HasIndex(nameof(ScheduleSlot.TenantId)).HasDatabaseName("ix_schedule_slots_tenant_id");
        });

        builder.Entity<StudioInstructor>(b =>
        {
            b.ToTable("studio_instructors", "scheduling");
            b.HasKey(i => i.Id);
            b.Property(i => i.Id)
             .HasConversion(id => id.Value, raw => new StudioInstructorId(raw))
             .HasColumnName("id");
            b.Property(i => i.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(i => i.DisplayName).HasColumnName("display_name").HasMaxLength(120);
            b.Property(i => i.LinkedActorId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new PlatformActorId(raw.Value) : (PlatformActorId?)null)
             .HasColumnName("linked_actor_id");
            b.Property(i => i.AvatarUrl).HasColumnName("avatar_url").HasMaxLength(2048);

            b.Ignore(i => i.DomainEvents);

            b.HasIndex(nameof(StudioInstructor.TenantId)).HasDatabaseName("ix_studio_instructors_tenant_id");
        });

        builder.Entity<RecurringSchedule>(b =>
        {
            b.ToTable("recurring_schedules", "scheduling", t =>
            {
                t.HasCheckConstraint("ck_recurring_schedules_online_link", "(format = 'Online') = (meeting_link IS NOT NULL)");
                t.HasCheckConstraint("ck_recurring_schedules_online_hall", "(format = 'Online') = (hall_id IS NULL)");
            });
            b.HasKey(r => r.Id);
            b.Property(r => r.Id)
             .HasConversion(id => id.Value, raw => new RecurringScheduleId(raw))
             .HasColumnName("id");
            b.Property(r => r.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(r => r.Title).HasColumnName("title").HasMaxLength(120);
            // #2507 — a series must declare its practice; every slot it materialises inherits it.
            b.Property(r => r.Discipline).HasColumnName("discipline").HasMaxLength(120);
            b.Property(r => r.Capacity).HasColumnName("capacity");
            b.Property(r => r.InstructorId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new StudioInstructorId(raw.Value) : (StudioInstructorId?)null)
             .HasColumnName("instructor_id");
            // #2530/#2534 — the space every occurrence happens in; required for an in-person template.
            // #6978 — null for an online one (the link is the venue); the CHECKs below keep the pair honest.
            b.Property(r => r.HallId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new HallId(raw.Value) : (HallId?)null)
             .HasColumnName("hall_id");
            // Same string persistence as the slot's `format` (no ordinal renumbering trap); every existing
            // template is in-person, which is the default the migration backfills.
            b.Property(r => r.Format).HasColumnName("format").HasConversion<string>().HasMaxLength(16)
             .HasDefaultValue(ClassFormat.InPerson);
            b.Property(r => r.MeetingLink)
             .HasConversion(
                 v => v.HasValue ? v.Value.Value : null,
                 s => string.IsNullOrEmpty(s) ? default(MeetingLink?) : MeetingLink.Create(s))
             .HasColumnName("meeting_link")
             .HasMaxLength(MeetingLink.MaxLength)
             .IsRequired(false);
            b.Property(r => r.DayOfWeek).HasColumnName("day_of_week");
            b.Property(r => r.StartTime).HasColumnName("start_time");
            b.Property(r => r.Duration).HasColumnName("duration");

            // #4543 — same shape and same reasoning as the slot's; every occurrence inherits this value.
            b.ComplexProperty(r => r.Owner, o =>
            {
                o.Property(x => x.Kind).HasColumnName("owner_kind").HasConversion<string>().HasMaxLength(32);
                o.Property(x => x.Id).HasColumnName("owner_id");
            });

            b.Ignore(r => r.DomainEvents);

            b.HasIndex(nameof(RecurringSchedule.TenantId)).HasDatabaseName("ix_recurring_schedules_tenant_id");
        });

        builder.Entity<Hall>(b =>
        {
            b.ToTable("halls", "scheduling");
            b.HasKey(h => h.Id);
            b.Property(h => h.Id)
             .HasConversion(id => id.Value, raw => new HallId(raw))
             .HasColumnName("id");
            b.Property(h => h.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(h => h.Name).HasColumnName("name").HasMaxLength(120);
            b.Property(h => h.Capacity).HasColumnName("capacity");
            b.Property(h => h.Equipment).HasColumnName("equipment").HasMaxLength(500);
            b.Property(h => h.PhotoUrl).HasColumnName("photo_url").HasMaxLength(2048);

            // #2530 — the practices this space welcomes. jsonb + a value comparer, mirroring
            // StudentProfile.DisciplinePreferences: a converted collection without a comparer is compared
            // by reference, so element-level edits are silently missed on save.
            var welcomed = b.Property(h => h.DisciplinesWelcomed)
             .HasColumnName("disciplines_welcomed")
             .HasColumnType("jsonb")
             .HasConversion(
                 list => JsonSerializer.Serialize(list, (JsonSerializerOptions?)null),
                 json => DeserializeDisciplines(json))
             .HasDefaultValueSql("'[]'::jsonb");
            welcomed.Metadata.SetValueComparer(new ValueComparer<IReadOnlyList<string>>(
                (a, c) => a != null && c != null && a.SequenceEqual(c),
                v => v.Aggregate(0, (h2, s2) => HashCode.Combine(h2, s2.GetHashCode())),
                v => (IReadOnlyList<string>)v.ToList()));

            b.Ignore(h => h.DomainEvents);

            b.HasIndex(nameof(Hall.TenantId)).HasDatabaseName("ix_halls_tenant_id");
        });

        builder.Entity<PractitionerAvailability>(b =>
        {
            b.ToTable("practitioner_availabilities", "scheduling");
            b.HasKey(a => a.Id);
            b.Property(a => a.Id)
             .HasConversion(id => id.Value, raw => new PractitionerAvailabilityId(raw))
             .HasColumnName("id");
            // IPlatformOwned, not ITenantOwned — see PractitionerAvailability's own header comment.
            b.Property(a => a.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(a => a.CreatedAtUtc).HasColumnName("created_at_utc");
            b.Property(a => a.UpdatedAtUtc).HasColumnName("updated_at_utc");

            // Whole-list jsonb, not OwnsMany — TimeRange is a `readonly record struct` (see the property's
            // own comment on PractitionerAvailability). Mirrors Hall.DisciplinesWelcomed's conversion shape.
            var ranges = b.Property(a => a.Ranges)
             .HasColumnName("ranges")
             .HasColumnType("jsonb")
             .HasConversion(
                 list => JsonSerializer.Serialize(list, (JsonSerializerOptions?)null),
                 json => DeserializeRanges(json))
             .HasDefaultValueSql("'[]'::jsonb");
            ranges.Metadata.SetValueComparer(new ValueComparer<IReadOnlyList<TimeRange>>(
                (a, c) => a != null && c != null && a.SequenceEqual(c),
                v => v.Aggregate(0, (h2, r2) => HashCode.Combine(h2, r2.GetHashCode())),
                v => (IReadOnlyList<TimeRange>)v.ToList()));

            b.Ignore(a => a.DomainEvents);

            // One row per practitioner, across every tenant — no tenant-scoped index, cross-studio by design.
            b.HasIndex(nameof(PractitionerAvailability.ActorId))
             .IsUnique()
             .HasDatabaseName("ix_practitioner_availabilities_actor_id");
        });

        // #4626 / DEC-098 — the local copy of Leasing's live grants. A PROJECTION: written only by the
        // outbox handler in Web, read only by slot creation, and owning no invariant of its own.
        builder.Entity<LeasedHostGrant>(b =>
        {
            b.ToTable("leased_host_grants", "scheduling");
            // Keyed by the LEASE, not a surrogate: the outbox delivers at least once, so a redelivered
            // activation must land on the one row rather than adding a second, and an ending must find
            // exactly what to remove.
            b.HasKey(g => g.HostLeaseId);
            b.Property(g => g.HostLeaseId).HasColumnName("host_lease_id");
            b.Property(g => g.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(g => g.GranteeActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("grantee_actor_id");
            b.Property(g => g.HallId)
             .HasConversion(id => id.HasValue ? id.Value.Value : (Guid?)null, raw => raw.HasValue ? new HallId(raw.Value) : (HallId?)null)
             .HasColumnName("hall_id");
            b.Property(g => g.RateKopecks).HasColumnName("rate_kopecks");
            b.Property(g => g.EffectiveFromUtc).HasColumnName("effective_from_utc");
            b.Property(g => g.EffectiveToUtc).HasColumnName("effective_to_utc");
            b.Property(g => g.ProjectedAtUtc).HasColumnName("projected_at_utc");
            b.Property(g => g.EndedAtUtc).HasColumnName("ended_at_utc");

            // The one query this table serves: "what does this actor hold at this venue".
            b.HasIndex(nameof(LeasedHostGrant.TenantId), nameof(LeasedHostGrant.GranteeActorId))
             .HasDatabaseName("ix_leased_host_grants_tenant_grantee");
        });
    }

    private static IReadOnlyList<TimeRange> DeserializeRanges(string json)
        => JsonSerializer.Deserialize<TimeRange[]>(json, (JsonSerializerOptions?)null) ?? [];

    private static IReadOnlyList<string> DeserializeDisciplines(string json)
        => JsonSerializer.Deserialize<string[]>(json, (JsonSerializerOptions?)null) ?? [];
}
