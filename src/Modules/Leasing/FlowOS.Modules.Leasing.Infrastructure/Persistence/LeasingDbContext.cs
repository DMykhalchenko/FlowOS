// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using FlowOS.Modules.Leasing.Domain.Rentals;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Leasing.Infrastructure.Persistence;

public sealed class LeasingDbContext : DbContext
{
    public LeasingDbContext(DbContextOptions<LeasingDbContext> options) : base(options) { }

    public DbSet<RentCharge> RentCharges => Set<RentCharge>();
    public DbSet<HostLease> HostLeases => Set<HostLease>();
    public DbSet<RentalTerms> RentalTerms => Set<RentalTerms>();
    public DbSet<HallRentalRequest> HallRentalRequests => Set<HallRentalRequest>();
    public DbSet<HallSeekRequest> HallSeekRequests => Set<HallSeekRequest>();
    public DbSet<HallSeekOffer> HallSeekOffers => Set<HallSeekOffer>();
    public DbSet<HallSeekNotice> HallSeekNotices => Set<HallSeekNotice>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);

        builder.Entity<HallSeekRequest>(b =>
        {
            b.ToTable("hall_seek_requests", "leasing");
            b.HasKey(r => r.Id);
            b.Property(r => r.Id)
             .HasConversion(id => id.Value, raw => HallSeekRequestId.From(raw))
             .HasColumnName("id");
            // The OWNER is a person: a platform actor, never a TenantId (IPlatformOwned).
            b.Property(r => r.TeacherActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("teacher_actor_id");

            // The day and part sets are stored as their NUMBERS (flag enums with explicit bits) and the duration as its MINUTES (explicit
            // values); the arrangement and the status as STRINGS, whose numbers carry no storage meaning.
            b.Property(r => r.WhenDays).HasConversion<int>().HasColumnName("when_days");
            b.Property(r => r.WhenParts).HasConversion<int>().HasColumnName("when_parts");
            b.Property(r => r.WhenTime).HasColumnName("when_time");
            b.Property(r => r.CitySlug).HasMaxLength(64).HasColumnName("city_slug");
            b.Property(r => r.DistrictSlug).HasMaxLength(64).HasColumnName("district_slug");
            b.Property(r => r.Duration).HasConversion<int>().HasColumnName("duration_minutes");
            b.Property(r => r.Arrangement).HasConversion<string>().HasMaxLength(16).HasColumnName("arrangement");
            b.Property(r => r.MaxHourPriceKopecks).HasColumnName("max_hour_price_kopecks");
            b.Property(r => r.People).HasColumnName("people");
            b.PrimitiveCollection<List<string>>("_needs").HasColumnName("needs");
            b.Property(r => r.Discipline).HasMaxLength(HallSeekRequest.MaxDisciplineLength).HasColumnName("discipline");

            b.Property(r => r.Status).HasConversion<string>().HasMaxLength(16).HasColumnName("status");
            b.Property(r => r.PublishedAtUtc).HasColumnName("published_at");
            b.Property(r => r.ExpiresAtUtc).HasColumnName("expires_at");
            b.Property(r => r.ResolvedAtUtc).HasColumnName("resolved_at");

            // xmin-backed optimistic concurrency (ADR-0029): the expiry sweep and a teacher's withdrawal can load the SAME Open row in
            // separate scopes; the second writer's SaveChanges throws instead of overwriting the first.
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();

            b.HasIndex(nameof(HallSeekRequest.TeacherActorId))
             .IsUnique()
             .HasFilter($"status = '{nameof(HallSeekStatus.Open)}'")
             .HasDatabaseName(HallSeekRequestRepository.OpenTeacherUniqueIndex);
            b.HasIndex(nameof(HallSeekRequest.Status), nameof(HallSeekRequest.ExpiresAtUtc))
             .HasDatabaseName("ix_hall_seek_requests_status_expires");
            // The host's read by city arrives with layer 3.
            b.HasIndex(nameof(HallSeekRequest.Status), nameof(HallSeekRequest.CitySlug))
             .HasDatabaseName("ix_hall_seek_requests_status_city");

            b.Ignore(r => r.When);
            b.Ignore(r => r.Place);
            b.Ignore(r => r.Needs);
            b.Ignore(r => r.ActorId);
            b.Ignore(r => r.DomainEvents);
        });

        builder.Entity<HallSeekOffer>(b =>
        {
            b.ToTable("hall_seek_offers", "leasing");
            b.HasKey(o => o.Id);
            b.Property(o => o.Id)
             .HasConversion(id => id.Value, raw => HallSeekOfferId.From(raw))
             .HasColumnName("id");
            // The HOST: the offer is its act and its data (ITenantOwned).
            b.Property(o => o.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(o => o.RequestId)
             .HasConversion(id => id.Value, raw => HallSeekRequestId.From(raw))
             .HasColumnName("request_id");
            b.Property(o => o.TeacherActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("teacher_actor_id");
            b.Property(o => o.HallId).HasColumnName("hall_id");
            b.Property(o => o.Days).HasConversion<int>().HasColumnName("days");
            b.Property(o => o.StartTime).HasColumnName("start_time");
            b.Property(o => o.Duration).HasConversion<int>().HasColumnName("duration_minutes");
            b.Property(o => o.FirstDate).HasColumnName("first_date");
            b.Property(o => o.UntilDate).HasColumnName("until_date");
            b.Property(o => o.QuotedKopecks).HasColumnName("quoted_kopecks");
            b.Property(o => o.Status).HasConversion<string>().HasMaxLength(16).HasColumnName("status");
            b.Property(o => o.OfferedAtUtc).HasColumnName("offered_at");

            // xmin-backed optimistic concurrency (ADR-0029): the teacher's answer (next layer) and a request closing race on the same row.
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();

            b.HasIndex(nameof(HallSeekOffer.RequestId), nameof(HallSeekOffer.HallId))
             .IsUnique()
             .HasFilter($"status = '{nameof(HallSeekOfferStatus.Offered)}'")
             .HasDatabaseName(HallSeekOfferRepository.LiveOfferUniqueIndex);
            b.HasIndex(nameof(HallSeekOffer.TenantId), nameof(HallSeekOffer.Status))
             .HasDatabaseName("ix_hall_seek_offers_tenant_status");
            b.HasIndex(nameof(HallSeekOffer.TeacherActorId))
             .HasDatabaseName("ix_hall_seek_offers_teacher");
            b.Ignore(o => o.DomainEvents);
        });

        // The teacher is told once per request (D52-X63u): the unique index on the request is the guarantee, and a handler that loses the race reads it as «already told».
        builder.Entity<HallSeekNotice>(b =>
        {
            b.ToTable("hall_seek_notices", "leasing");
            b.HasKey(n => n.Id);
            b.Property(n => n.Id)
             .HasConversion(id => id.Value, raw => HallSeekNoticeId.From(raw))
             .HasColumnName("id");
            b.Property(n => n.RequestId)
             .HasConversion(id => id.Value, raw => HallSeekRequestId.From(raw))
             .HasColumnName("request_id");
            b.Property(n => n.TeacherActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("teacher_actor_id");
            b.Property(n => n.HallId).HasColumnName("hall_id");
            // Persisted as an ordinal (append-only, see HallSeekNoticeTrigger).
            b.Property(n => n.Trigger).HasConversion<int>().HasColumnName("trigger");
            b.Property(n => n.NotifiedAtUtc).HasColumnName("notified_at");
            b.Property(n => n.WindowEndUtc).HasColumnName("window_end");
            b.Ignore(n => n.ActorId);
            b.HasIndex(nameof(HallSeekNotice.RequestId)).IsUnique().HasDatabaseName(HallSeekNoticeRepository.RequestUniqueIndex);
            b.HasIndex(nameof(HallSeekNotice.TeacherActorId)).HasDatabaseName("ix_hall_seek_notices_teacher");
            b.Ignore(n => n.DomainEvents);
        });

        builder.Entity<HostLease>(b =>
        {
            b.ToTable("host_leases", "leasing");
            b.HasKey(l => l.Id);
            b.Property(l => l.Id)
             .HasConversion(id => id.Value, raw => new HostLeaseId(raw))
             .HasColumnName("id");
            // The studio GRANTING the space.
            b.Property(l => l.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(l => l.GranteeActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("grantee_actor_id");
            // Opaque: Scheduling's HallId as a bare Guid, never that module's type. Null = every hall.
            b.Property(l => l.HallId).HasColumnName("hall_id");
            b.Property(l => l.EffectiveFromUtc).HasColumnName("effective_from_utc");
            b.Property(l => l.EffectiveToUtc).HasColumnName("effective_to_utc");
            b.Property(l => l.RateKopecks).HasColumnName("rate_kopecks");
            b.Property(l => l.Status).HasColumnName("status");
            b.Property(l => l.ProposedAt).HasColumnName("proposed_at");
            b.Property(l => l.AcceptedAt).HasColumnName("accepted_at");
            b.Property(l => l.TerminatedAt).HasColumnName("terminated_at");
            b.Property(l => l.EndReasonCode).HasColumnName("end_reason_code").HasMaxLength(256);
            b.Ignore(l => l.DomainEvents);

            b.HasIndex(nameof(HostLease.TenantId)).HasDatabaseName("ix_host_leases_tenant_id");
            // The grantee's own list, which crosses tenants by construction — a practitioner leases from
            // several venues, and that is the whole point of the grant.
            b.HasIndex(nameof(HostLease.GranteeActorId)).HasDatabaseName("ix_host_leases_grantee_actor_id");
        });

        builder.Entity<RentalTerms>(b =>
        {
            b.ToTable("rental_terms", "leasing");
            b.HasKey(t => t.Id);
            b.Property(t => t.Id)
             .HasConversion(id => id.Value, raw => new RentalTermsId(raw))
             .HasColumnName("id");
            // The LANDLORD, as on RentCharge and HostLease.
            b.Property(t => t.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            // Opaque: Scheduling's HallId as a bare Guid. Null = the studio's default row.
            b.Property(t => t.HallId).HasColumnName("hall_id");
            b.Property(t => t.HourPriceKopecks).HasColumnName("hour_price_kopecks");
            b.Property(t => t.EveningPriceKopecks).HasColumnName("evening_price_kopecks");
            b.Property(t => t.EveningFrom).HasColumnName("evening_from");
            b.Property(t => t.EveningToMinutes).HasColumnName("evening_to_minutes");
            b.Property(t => t.WeekendAllDayEvening).HasColumnName("weekend_all_day_evening");
            // Ordinal (RentalTerms' enum is append-only), like RentCharge.Status.
            b.Property(t => t.Confirmation).HasColumnName("confirmation");
            b.Property(t => t.FreeCancelHours).HasColumnName("free_cancel_hours");
            b.Property(t => t.MinimumMinutes).HasColumnName("minimum_minutes");
            b.Property(t => t.OwnScheduleWins).HasColumnName("own_schedule_wins");
            // uuid[] through the private backing list; the public view of it is a read-only projection.
            b.PrimitiveCollection<List<Guid>>("_freeFor").HasColumnName("free_for_actor_ids");
            b.Ignore(t => t.FreeForActorIds);
            // Seven segments, Sunday first; an empty column is a studio that has stated no hours (RentalHours.Closed).
            b.Property(t => t.Hours)
             .HasConversion(h => h.Encode(), raw => RentalHours.Decode(raw))
             .HasColumnName("rental_hours")
             .HasMaxLength(100)
             .HasDefaultValue(RentalHours.Closed);
            b.Property(t => t.IsRentable).HasColumnName("is_rentable");
            b.Property(t => t.RentableSince).HasColumnName("rentable_since");
            b.Property(t => t.UpdatedAt).HasColumnName("updated_at");
            b.Ignore(t => t.DomainEvents);

            // A studio holds a handful of rows, so the two unique indexes below are the only ones it needs.
            // One row per (landlord, hall). Postgres treats NULLs as distinct in a unique index, so the
            // default row (hall_id NULL) needs its own partial index or a studio could hold two defaults.
            b.HasIndex(t => new { t.TenantId, t.HallId })
             .IsUnique()
             .HasFilter("hall_id IS NOT NULL")
             .HasDatabaseName("uq_rental_terms_tenant_hall");
            b.HasIndex(t => t.TenantId)
             .IsUnique()
             .HasFilter("hall_id IS NULL")
             .HasDatabaseName("uq_rental_terms_tenant_default");
        });

        builder.Entity<HallRentalRequest>(b =>
        {
            b.ToTable("hall_rental_requests", "leasing");
            b.HasKey(r => r.Id);
            b.Property(r => r.Id)
             .HasConversion(id => id.Value, raw => new HallRentalRequestId(raw))
             .HasColumnName("id");
            // The LANDLORD, as on RentCharge, HostLease and RentalTerms.
            b.Property(r => r.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(r => r.RequesterActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("requester_actor_id");
            // Opaque: Scheduling's HallId as a bare Guid.
            b.Property(r => r.HallId).HasColumnName("hall_id");
            b.Property(r => r.WindowStartUtc).HasColumnName("window_start_utc");
            b.Property(r => r.WindowEndUtc).HasColumnName("window_end_utc");
            b.Property(r => r.FreeCancelHours).HasColumnName("free_cancel_hours");
            // Ordinals (HallRentalStatus / RentalParty are append-only), like RentCharge.Status.
            b.Property(r => r.Status).HasColumnName("status");
            b.Property(r => r.PriceKopecks).HasColumnName("price_kopecks");
            b.Property(r => r.HostLeaseId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new HostLeaseId(raw.Value) : (HostLeaseId?)null)
             .HasColumnName("host_lease_id");
            b.Property(r => r.RequestedAt).HasColumnName("requested_at");
            b.Property(r => r.DecidedAt).HasColumnName("decided_at");
            b.Property(r => r.CancelledAt).HasColumnName("cancelled_at");
            b.Property(r => r.CancelledBy).HasColumnName("cancelled_by");
            b.Property(r => r.ReasonCode).HasColumnName("reason_code").HasMaxLength(256);
            b.Ignore(r => r.DomainEvents);

            // The landlord's list, and the overlap read of a hall's confirmed windows.
            b.HasIndex(r => new { r.TenantId, r.HallId, r.Status }).HasDatabaseName("ix_hall_rental_requests_tenant_hall_status");
            // The requester's own list, which crosses tenants by construction.
            b.HasIndex(r => r.RequesterActorId).HasDatabaseName("ix_hall_rental_requests_requester_actor_id");
            // #8013 — one live request (Pending or Confirmed, the ordinals 0 and 1) per requester, hall and window: the backstop under the hall lock and FindActiveAsync, so a second row cannot exist
            // whatever path writes it. Declined and Cancelled rows are history and repeat freely.
            b.HasIndex(r => new { r.TenantId, r.HallId, r.RequesterActorId, r.WindowStartUtc, r.WindowEndUtc })
             .IsUnique()
             .HasFilter("status IN (0, 1)")
             .HasDatabaseName("ux_hall_rental_requests_live_window");
        });

        builder.Entity<RentCharge>(b =>
        {
            b.ToTable("rent_charges", "leasing");
            b.HasKey(c => c.Id);
            b.Property(c => c.Id)
             .HasConversion(id => id.Value, raw => new RentChargeId(raw))
             .HasColumnName("id");
            // The LANDLORD — the studio whose hall it is and the party owed (DEC-096).
            b.Property(c => c.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            // The same complex-property shape and string-valued Kind as Payments' ConnectionOwner/Payee,
            // so a charge and the rail a settlement ran through compare column-for-column.
            b.ComplexProperty(c => c.Payer, p =>
            {
                p.Property(x => x.Kind).HasColumnName("payer_kind").HasConversion<string>().HasMaxLength(32);
                p.Property(x => x.Id).HasColumnName("payer_id");
            });
            b.Property(c => c.LeaseId)
             .HasConversion(id => id.Value, raw => new HostLeaseId(raw))
             .HasColumnName("lease_id");
            b.Property(c => c.OccurrenceRef).HasColumnName("occurrence_ref").HasMaxLength(128);
            b.Property(c => c.AmountKopecks).HasColumnName("amount_kopecks");
            b.Property(c => c.Status).HasColumnName("status");
            b.Property(c => c.RecordedAt).HasColumnName("recorded_at");
            b.Property(c => c.SettledAt).HasColumnName("settled_at");
            b.Property(c => c.WaivedAt).HasColumnName("waived_at");
            b.Property(c => c.CancelledAt).HasColumnName("cancelled_at");
            b.Property(c => c.TerminalReasonCode).HasColumnName("terminal_reason_code").HasMaxLength(256);
            b.Property(c => c.LateCancelledAt).HasColumnName("late_cancelled_at");
            b.Property(c => c.LateCancellationReasonCode).HasColumnName("late_cancellation_reason_code").HasMaxLength(256);
            // Mapping hygiene (#3187): a List<object> is not a column. The outbox interceptor reads the
            // events off the tracked instance at SaveChanges, so ignoring the column still publishes them.
            b.Ignore(c => c.DomainEvents);

            b.HasIndex(nameof(RentCharge.TenantId)).HasDatabaseName("ix_rent_charges_tenant_id");
            // One charge per rented occurrence (DEC-096), held by the database and not only by the
            // application layer's find-first read: the raiser is an outbox handler and the outbox
            // delivers at least once, so two concurrent redeliveries can both pass that read. Terminal
            // rows are included deliberately — a cancelled occurrence does not recur under the same ref.
            b.HasIndex(nameof(RentCharge.TenantId), nameof(RentCharge.OccurrenceRef))
             .IsUnique()
             .HasDatabaseName("uq_rent_charges_tenant_occurrence_ref");
            b.HasIndex(nameof(RentCharge.LeaseId)).HasDatabaseName("ix_rent_charges_lease_id");

            // The PAYER's own list — the practitioner's "what do I owe" read, which crosses tenants by
            // construction (a teacher rents from several venues). EF cannot index the members of a
            // complex property, so this index is owned by the migration, exactly as
            // uq_payment_connection_owner is (see PaymentsDbContext). Anyone replacing the
            // ComplexProperty above with two scalar properties should move it back up here.
        });
    }
}
