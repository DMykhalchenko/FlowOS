// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence;

public sealed class MembershipsDbContext : DbContext
{
    public MembershipsDbContext(DbContextOptions<MembershipsDbContext> options) : base(options) { }

    public DbSet<Membership> Memberships => Set<Membership>();
    public DbSet<MembershipPlan> MembershipPlans => Set<MembershipPlan>();
    public DbSet<TeacherMembershipPlan> TeacherMembershipPlans => Set<TeacherMembershipPlan>();
    public DbSet<TeacherMembership> TeacherMemberships => Set<TeacherMembership>();
    public DbSet<TeacherMembershipSale> TeacherMembershipSales => Set<TeacherMembershipSale>();
    public DbSet<TeacherGiftOrder> TeacherGiftOrders => Set<TeacherGiftOrder>();
    public DbSet<MembershipPurchase> MembershipPurchases => Set<MembershipPurchase>();
    public DbSet<MembershipGift> MembershipGifts => Set<MembershipGift>();
    public DbSet<TeacherMembershipGift> TeacherMembershipGifts => Set<TeacherMembershipGift>();
    public DbSet<MembershipInvite> MembershipInvites => Set<MembershipInvite>();
    public DbSet<MembershipExtensionPayment> MembershipExtensionPayments => Set<MembershipExtensionPayment>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);

        builder.Entity<Membership>(b =>
        {
            b.ToTable("memberships", "memberships");
            b.HasKey(m => m.Id);
            b.Property(m => m.Id)
             .HasConversion(id => id.Value, raw => new MembershipId(raw))
             .HasColumnName("id");
            b.Property(m => m.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(m => m.ClientId)
             .HasConversion(id => id.Value, raw => new MembershipClientId(raw))
             .HasColumnName("client_id");
            b.Property(m => m.PlanName).HasColumnName("plan_name").HasMaxLength(Membership.PlanNameMaxLength);
            b.Property(m => m.RemainingVisits).HasColumnName("remaining_visits");
            b.Property(m => m.IsUnlimited).HasColumnName("is_unlimited").HasDefaultValue(false);
            // The sentinel is stated, not changed: PlanScopes.Ensure refuses a scope that applies to nothing, so 0 is never a stored value (#13305).
            b.Property(m => m.Scope).HasColumnName("scope").HasConversion<int>().HasDefaultValue(PlanScopes.Default).HasSentinel(PlanScope.None);
            b.Ignore(m => m.CoversIndividualSessions);
            b.Property(m => m.Status).HasColumnName("status");
            b.Property(m => m.ValidFrom).HasColumnName("valid_from");
            b.Property(m => m.ValidUntil).HasColumnName("valid_until");
            b.Property(m => m.PurchasedAt).HasColumnName("purchased_at");
            b.Property(m => m.SourceBookingId).HasColumnName("source_booking_id");
            // DEC-418 (#10847) — the pause allowance copied from the plan (null = no rule), the days given to the term, the pause's first day.
            b.Property(m => m.PauseDaysAllowed).HasColumnName("pause_days_allowed");
            b.Property(m => m.PauseDaysUsed).HasColumnName("pause_days_used").HasDefaultValue(0);
            b.Property(m => m.PausedSince).HasColumnName("paused_since");
            b.Ignore(m => m.PauseDaysRemaining);
            // DEC-419 (#10848) — null once the term is fixed (and for every membership that never had an open one).
            b.Property(m => m.TermStartLatestOn).HasColumnName("term_start_latest_on");
            b.Ignore(m => m.IsTermOpen);
            // #10946 — the kind the membership came from, for the kinds list's «N активних»; a label, not a foreign key (the terms are copies).
            b.Property(m => m.SourcePlanId).HasColumnName("source_plan_id");
            b.HasIndex(nameof(Membership.TenantId), nameof(Membership.SourcePlanId)).HasFilter("source_plan_id IS NOT NULL");
            // DEC-405 (#10302) — one membership per cancelled-class booking, enforced by the database.
            b.HasIndex(nameof(Membership.TenantId), nameof(Membership.SourceBookingId))
             .IsUnique()
             .HasFilter("source_booking_id IS NOT NULL")
             .HasDatabaseName("uq_memberships_tenant_source_booking");
            b.Ignore(m => m.DomainEvents);

            // ADR-0029 / #8798 — xmin-backed optimistic concurrency (same contract as ActOccurrence, #8652). Two consumptions of
            // DIFFERENT attendances load the same row, both see a visit left, both decrement; the per-attendance unique index
            // below cannot see that. The shadow property redirects EF's row-version check to Postgres's own `xmin` (no real
            // column), so the second SaveChanges throws instead, and its outbox rows die with its transaction.
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            // #3093 — ValidFromDate/ValidUntilDate are DERIVED from ValidFrom/ValidUntil (#3066). Ignored
            // explicitly because EF maps get-only properties by default, and a stored copy of a derived
            // value is a second source of the same truth — which drifts, and whose stored version wins.
            b.Ignore(m => m.ValidFromDate);
            b.Ignore(m => m.ValidUntilDate);

            // #3093 — THE IDEMPOTENCY OF TryConsumeVisit, MADE DURABLE.
            //
            // Its own table, keyed on (membership, attendance). That composite key IS the uniqueness
            // constraint, so a second attempt to draw a visit for the same attendance is refused BY THE
            // DATABASE — not by an in-memory set that empties on reload and cannot see a concurrent writer.
            //
            // Before this, the guarantee documented on TryConsumeVisit held only inside one loaded
            // instance. A redelivered event or a retry arrives on a fresh one, so the check it exists for
            // was exactly the check it could not perform; two simultaneous consumptions likewise both
            // passed. Either way someone's paid visit is spent twice, silently.
            b.Property(m => m.Seats).HasColumnName("seats").HasDefaultValue(1).ValueGeneratedNever();
            b.Property(m => m.AllowsChildren).HasColumnName("allows_children").HasDefaultValue(false).ValueGeneratedNever();
            b.Ignore(m => m.IsShared);

            // DEC-451 — the people besides the owner. The surrogate key is store-generated for the reason #3114 gives below.
            b.OwnsMany(m => m.Members, c =>
            {
                c.ToTable("membership_members", "memberships");
                c.WithOwner().HasForeignKey("membership_id");
                c.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
                c.HasKey(x => x.Id);
                c.Property(x => x.ClientId)
                 .HasConversion(id => id.Value, raw => new MembershipClientId(raw))
                 .HasColumnName("client_id");
                c.Property(x => x.IsChild).HasColumnName("is_child");
                c.Property(x => x.AddedAt).HasColumnName("added_at");
                c.HasIndex("membership_id", nameof(MembershipMember.ClientId)).IsUnique().HasDatabaseName("ux_membership_members_person");
                c.HasIndex(x => x.ClientId).HasDatabaseName("ix_membership_members_client");
            });
            b.Navigation(m => m.Members).UsePropertyAccessMode(PropertyAccessMode.Field);

            b.OwnsMany(m => m.ConsumedVisits, c =>
            {
                c.ToTable("membership_consumed_visits", "memberships");
                c.WithOwner().HasForeignKey("membership_id");
                c.Property(v => v.MemberClientId).HasColumnName("member_client_id");
                c.Property(v => v.AttendanceId).HasColumnName("attendance_id");

                // #3114 — the key is a STORE-GENERATED surrogate, not the composite
                // (membership_id, attendance_id) it used to be. That composite was entirely
                // caller-supplied, and EF classifies a child discovered on a tracked parent by whether
                // its key already carries a value: a new ConsumedVisit therefore arrived as Modified —
                // an existing row — and since all of its properties were key parts, the "update" had no
                // column to write and EF emitted NO SQL. Everything below was correct and unreachable.
                c.Property(v => v.Id).HasColumnName("id").ValueGeneratedOnAdd();
                c.HasKey(v => v.Id);

                // #3093 — UNIQUE ON THE ATTENDANCE ALONE, not on the (membership, attendance) pair.
                //
                // The composite key above only stops ONE membership drawing the same attendance twice. It
                // does not stop TWO memberships each drawing a visit for the same attendance — and that is
                // reachable: the (TenantId, ClientId) index on memberships is not unique, so a client may
                // hold several at once (owner ruling 2026-07-20: consumption draws from the one expiring
                // soonest). A retry that resolves to a different membership than the first attempt would
                // then spend two visits for one class, and the composite key would permit it.
                //
                // An attendance is one person at one class. It draws at most ONE visit, from anyone.
                // AttendanceId is a Guid and globally unique, so the constraint needs no tenant scope.
                c.HasIndex(v => v.AttendanceId)
                 .IsUnique()
                 .HasDatabaseName("ux_membership_consumed_visits_attendance");
            });
            b.Navigation(m => m.ConsumedVisits).UsePropertyAccessMode(PropertyAccessMode.Field);

            b.HasIndex(nameof(Membership.TenantId)).HasDatabaseName("ix_memberships_tenant_id");
            b.HasIndex(nameof(Membership.TenantId), nameof(Membership.ClientId))
             .HasDatabaseName("ix_memberships_tenant_client");
        });

        // #3729 — the sellable catalog entry. Its own table; no FK from memberships back to it, because a
        // membership copies a plan's terms at issue time and must survive the plan being edited or
        // withdrawn (see MembershipPlan.Deactivate).
        builder.Entity<MembershipPlan>(b =>
        {
            b.ToTable("membership_plans", "memberships");
            b.HasKey(p => p.Id);
            b.Property(p => p.Id)
             .HasConversion(id => id.Value, raw => new MembershipPlanId(raw))
             .HasColumnName("id");
            b.Property(p => p.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(p => p.Name).HasColumnName("name").HasMaxLength(128);
            b.Property(p => p.VisitCount).HasColumnName("visit_count");
            b.Property(p => p.IsUnlimited).HasColumnName("is_unlimited");
            b.Property(p => p.ValidityDays).HasColumnName("validity_days");
            b.Property(p => p.PriceKopecks).HasColumnName("price_kopecks");
            b.Property(p => p.Scope).HasColumnName("scope").HasConversion<int>().HasDefaultValue(PlanScopes.Default).HasSentinel(PlanScope.None);
            b.Property(p => p.PauseDaysAllowed).HasColumnName("pause_days_allowed");
            b.Property(p => p.FirstVisitStartWithinDays).HasColumnName("first_visit_start_within_days");
            // D52-X39 (#11551) — null = the plan is not sold as a gift.
            b.Property(p => p.GiftValidMonths).HasColumnName("gift_valid_months");
            b.Property(p => p.Seats).HasColumnName("seats").HasDefaultValue(1);
            b.Property(p => p.AllowsChildren).HasColumnName("allows_children").HasDefaultValue(false);
            // #10850 — the plan's «Умови користування» text, null = none.
            b.Property(p => p.TermsText).HasColumnName("terms_text").HasMaxLength(MembershipPlan.TermsTextMaxLength);
            b.Ignore(p => p.CoversIndividualSessions);
            b.Property(p => p.IsActive).HasColumnName("is_active");
            b.Ignore(p => p.DomainEvents);
            // InitialVisits is DERIVED from IsUnlimited/VisitCount — ignored for the same reason
            // ValidFromDate/ValidUntilDate are above (#3093): EF maps get-only properties by default, and a
            // stored copy of a derived value is a second source of one truth, whose stored version wins.
            b.Ignore(p => p.InitialVisits);

            // The storefront's only query is "what is this tenant currently offering" (#3740), so the
            // active flag belongs in the index, not just the predicate — mirrors ix_rewards_tenant_active.
            b.HasIndex(nameof(MembershipPlan.TenantId), nameof(MembershipPlan.IsActive))
             .HasDatabaseName("ix_membership_plans_tenant_active");
        });

        // DEC-417 (#9266) — a TEACHER's package: its own tables, owned by the teacher's platform actor, with no tenant_id column at
        // all (IPlatformOwned, DEC-011). Nothing here shares a table or an index with a studio's plan or membership, which is what
        // keeps the two owners' data from ever being read through one another (DEC-276 G1).
        builder.Entity<TeacherMembershipPlan>(b =>
        {
            b.ToTable("teacher_membership_plans", "memberships");
            b.HasKey(p => p.Id);
            b.Property(p => p.Id)
             .HasConversion(id => id.Value, raw => new MembershipPlanId(raw))
             .HasColumnName("id");
            b.Property(p => p.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(p => p.Name).HasColumnName("name").HasMaxLength(128);
            b.Property(p => p.VisitCount).HasColumnName("visit_count");
            b.Property(p => p.IsUnlimited).HasColumnName("is_unlimited");
            b.Property(p => p.ValidityDays).HasColumnName("validity_days");
            b.Property(p => p.PriceKopecks).HasColumnName("price_kopecks");
            b.Property(p => p.Scope).HasColumnName("scope").HasConversion<int>().HasDefaultValue(PlanScopes.Default).HasSentinel(PlanScope.None);
            b.Property(p => p.IsActive).HasColumnName("is_active");
            b.Property(p => p.GiftValidMonths).HasColumnName("gift_valid_months");
            b.Ignore(p => p.DomainEvents);
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.HasIndex(nameof(TeacherMembershipPlan.ActorId), nameof(TeacherMembershipPlan.IsActive))
             .HasDatabaseName("ix_teacher_membership_plans_actor_active");
        });

        builder.Entity<TeacherMembership>(b =>
        {
            b.ToTable("teacher_memberships", "memberships");
            b.HasKey(m => m.Id);
            b.Property(m => m.Id)
             .HasConversion(id => id.Value, raw => new MembershipId(raw))
             .HasColumnName("id");
            b.Property(m => m.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(m => m.StudentId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("student_id");
            b.Property(m => m.PlanName).HasColumnName("plan_name").HasMaxLength(Membership.PlanNameMaxLength);
            b.Property(m => m.RemainingVisits).HasColumnName("remaining_visits");
            b.Property(m => m.IsUnlimited).HasColumnName("is_unlimited").HasDefaultValue(false);
            b.Property(m => m.Scope).HasColumnName("scope").HasConversion<int>().HasDefaultValue(PlanScopes.Default).HasSentinel(PlanScope.None);
            b.Property(m => m.Status).HasColumnName("status");
            b.Property(m => m.ValidFrom).HasColumnName("valid_from");
            b.Property(m => m.ValidUntil).HasColumnName("valid_until");
            b.Ignore(m => m.DomainEvents);

            // The same two guarantees Membership has (ADR-0029, #3093): xmin optimistic concurrency, so two consumptions of
            // different attendances cannot both take the last visit; and one visit per attendance, enforced by the database.
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.OwnsMany(m => m.ConsumedVisits, c =>
            {
                c.ToTable("teacher_membership_consumed_visits", "memberships");
                c.WithOwner().HasForeignKey("teacher_membership_id");
                c.Property(v => v.AttendanceId).HasColumnName("attendance_id");
                c.Property(v => v.Id).HasColumnName("id").ValueGeneratedOnAdd();
                c.Ignore(v => v.MemberClientId);
                c.HasKey(v => v.Id);
                c.HasIndex(v => v.AttendanceId)
                 .IsUnique()
                 .HasDatabaseName("ux_teacher_membership_consumed_visits_attendance");
            });
            b.Navigation(m => m.ConsumedVisits).UsePropertyAccessMode(PropertyAccessMode.Field);

            b.HasIndex(nameof(TeacherMembership.ActorId), nameof(TeacherMembership.StudentId))
             .HasDatabaseName("ix_teacher_memberships_actor_student");
            b.HasIndex(nameof(TeacherMembership.StudentId)).HasDatabaseName("ix_teacher_memberships_student");
        });

        // #12666 — a teacher's sale awaiting payment (owner 11.12, option c): no tenant, no Order. No foreign key to the plan, for the reason MembershipPurchase
        // gives below: the terms and price are snapshotted at sale and never re-read. Status and method are strings, so a value can be added anywhere.
        builder.Entity<TeacherMembershipSale>(b =>
        {
            b.ToTable("teacher_membership_sales", "memberships");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasConversion(id => id.Value, raw => new TeacherMembershipSaleId(raw)).HasColumnName("id");
            b.Property(x => x.ActorId).HasConversion(id => id.Value, raw => new PlatformActorId(raw)).HasColumnName("actor_id");
            b.Property(x => x.StudentId).HasConversion(id => id.Value, raw => new PlatformActorId(raw)).HasColumnName("student_id");
            b.Property(x => x.PlanId).HasConversion(id => id.Value, raw => new MembershipPlanId(raw)).HasColumnName("plan_id");
            b.Property(x => x.PlanName).HasColumnName("plan_name").HasMaxLength(Membership.PlanNameMaxLength);
            b.Property(x => x.VisitCount).HasColumnName("visit_count");
            b.Property(x => x.IsUnlimited).HasColumnName("is_unlimited");
            b.Property(x => x.ValidityDays).HasColumnName("validity_days");
            b.Property(x => x.Scope).HasColumnName("scope").HasConversion<int>();
            b.Property(x => x.PriceKopecks).HasColumnName("price_kopecks");
            b.Property(x => x.FirstDay).HasColumnName("first_day");
            b.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(32);
            b.Property(x => x.PaidWith).HasColumnName("paid_with").HasConversion<string>().HasMaxLength(32);
            b.Property(x => x.SoldAt).HasColumnName("sold_at");
            b.Property(x => x.ClosedAt).HasColumnName("closed_at");
            b.Property(x => x.MembershipId)
             .HasConversion(id => id.HasValue ? id.Value.Value : (Guid?)null, raw => raw.HasValue ? new MembershipId(raw.Value) : null)
             .HasColumnName("membership_id");
            b.Ignore(x => x.DomainEvents);
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.HasIndex(nameof(TeacherMembershipSale.ActorId), nameof(TeacherMembershipSale.Status))
             .HasDatabaseName("ix_teacher_membership_sales_actor_status");
            b.HasIndex(nameof(TeacherMembershipSale.StudentId)).HasDatabaseName("ix_teacher_membership_sales_student");
        });

        // #3733 — the purchase attempt. Deliberately NO foreign key to membership_plans: the plan's terms
        // are snapshotted onto this row at request time and never re-read, so the purchase must survive its
        // plan being edited or deleted. An FK here would suggest the live plan is the source of truth for
        // what was bought, which is exactly the inference the snapshot exists to prevent.
        builder.Entity<MembershipPurchase>(b =>
        {
            b.ToTable("membership_purchases", "memberships");
            b.HasKey(p => p.Id);
            // ADR-0029 / #10937 L3 — xmin-backed optimistic concurrency, as Membership has it. Two settlement events of ONE purchase (cash accepted and the online payment settling) are in different outbox
            // batches (SKIP LOCKED), both read `Requested`, both grant: the status guard in MembershipGrantOnSettlementHandler is a plain read and cannot see the other writer. With the row version the second
            // SaveChanges is refused, its membership dies with its transaction, and its retry reads `Completed` and returns.
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.Property(p => p.Id)
             .HasConversion(id => id.Value, raw => new MembershipPurchaseId(raw))
             .HasColumnName("id");
            b.Property(p => p.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(p => p.ClientId)
             .HasConversion(id => id.Value, raw => new MembershipClientId(raw))
             .HasColumnName("client_id");
            b.Property(p => p.PlanId)
             .HasConversion(id => id.Value, raw => new MembershipPlanId(raw))
             .HasColumnName("plan_id");
            b.Property(p => p.PlanName).HasColumnName("plan_name").HasMaxLength(128);
            b.Property(p => p.VisitCount).HasColumnName("visit_count");
            b.Property(p => p.IsUnlimited).HasColumnName("is_unlimited");
            b.Property(p => p.ValidityDays).HasColumnName("validity_days");
            b.Property(p => p.PriceKopecks).HasColumnName("price_kopecks");
            b.Property(p => p.Scope).HasColumnName("scope").HasConversion<int>().HasDefaultValue(PlanScopes.Default).HasSentinel(PlanScope.None);
            b.Property(p => p.PauseDaysAllowed).HasColumnName("pause_days_allowed");
            b.Property(p => p.FirstVisitStartWithinDays).HasColumnName("first_visit_start_within_days");
            // #10850 — the plan's terms text as the buyer saw it.
            b.Property(p => p.TermsText).HasColumnName("terms_text").HasMaxLength(MembershipPlan.TermsTextMaxLength);
            b.Ignore(p => p.CoversIndividualSessions);
            b.Property(p => p.Status).HasColumnName("status");
            b.Property(p => p.RequestedAt).HasColumnName("requested_at");
            b.Property(p => p.CompletedAt).HasColumnName("completed_at");
            b.Property(p => p.CancelledAt).HasColumnName("cancelled_at");
            b.Property(p => p.CancellationReason).HasColumnName("cancellation_reason").HasMaxLength(128);
            // #12748 — first and last non-direct touch, jsonb as on a booking.
            foreach (var (touch, column) in new[] { (nameof(MembershipPurchase.Attribution), "attribution"), (nameof(MembershipPurchase.LastTouch), "last_touch") })
            {
                b.Property<AttributionInfo?>(touch)
                 .HasColumnName(column)
                 .HasColumnType("jsonb")
                 .HasConversion(
                     v => v == null ? null : System.Text.Json.JsonSerializer.Serialize(v, (System.Text.Json.JsonSerializerOptions?)null),
                     v => string.IsNullOrEmpty(v) ? (AttributionInfo?)null : System.Text.Json.JsonSerializer.Deserialize<AttributionInfo?>(v, (System.Text.Json.JsonSerializerOptions?)null));
            }
            b.Property(p => p.MembershipId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new MembershipId(raw.Value) : null)
             .HasColumnName("membership_id");
            // D52-X39 (#11551) — a gift purchase; all null for an ordinary one.
            b.Property(p => p.GiftBuyer)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new PlatformActorId(raw.Value) : null)
             .HasColumnName("gift_buyer_actor_id");
            b.Property(p => p.GiftRecipientName).HasColumnName("gift_recipient_name").HasMaxLength(MembershipGift.RecipientNameMaxLength);
            b.Property(p => p.GiftWish).HasColumnName("gift_wish").HasMaxLength(MembershipGift.WishMaxLength);
            b.Property(p => p.GiftValidMonths).HasColumnName("gift_valid_months");
            b.Property(p => p.Seats).HasColumnName("seats").HasDefaultValue(1);
            b.Property(p => p.AllowsChildren).HasColumnName("allows_children").HasDefaultValue(false);
            b.Property(p => p.GiftId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new MembershipGiftId(raw.Value) : null)
             .HasColumnName("gift_id");
            b.Ignore(p => p.IsGift);
            b.Ignore(p => p.DomainEvents);
            // Derived from IsUnlimited/VisitCount — ignored for the same reason as MembershipPlan's (#3093):
            // a stored copy of a derived value is a second source of one truth, and the stored one wins.
            b.Ignore(p => p.InitialVisits);

            b.HasIndex(nameof(MembershipPurchase.TenantId), nameof(MembershipPurchase.ClientId))
             .HasDatabaseName("ix_membership_purchases_tenant_client");
            // #3741's "resume my unfinished purchase" reads exactly this: the tenant's outstanding attempts.
            b.HasIndex(nameof(MembershipPurchase.TenantId), nameof(MembershipPurchase.Status))
             .HasDatabaseName("ix_membership_purchases_tenant_status");
        });

        // D52-X39 / DEC-426 (#11551) — a gift of a space's plan. The code opens it from any address, so it is unique across every space; one purchase pays for one gift.
        // DEC-451 (#13667) — the link into a shared membership.
        builder.Entity<MembershipInvite>(b =>
        {
            b.ToTable("membership_invites", "memberships");
            b.HasKey(i => i.Id);
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.Property(i => i.Id).HasConversion(id => id.Value, raw => new MembershipInviteId(raw)).HasColumnName("id");
            b.Property(i => i.TenantId).HasConversion(id => id.Value, raw => new TenantId(raw)).HasColumnName("tenant_id");
            b.Property(i => i.MembershipId).HasConversion(id => id.Value, raw => new MembershipId(raw)).HasColumnName("membership_id");
            b.Property(i => i.Code).HasConversion(code => code.Value, raw => GiftCode.Parse(raw)).HasColumnName("code").HasMaxLength(GiftCode.Length);
            b.Property(i => i.InvitedBy).HasConversion(id => id.Value, raw => new PlatformActorId(raw)).HasColumnName("invited_by_actor_id");
            b.Property(i => i.CreatedAt).HasColumnName("created_at");
            b.Property(i => i.ExpiresAt).HasColumnName("expires_at");
            b.Property(i => i.AcceptedBy)
             .HasConversion(id => id.HasValue ? id.Value.Value : (Guid?)null, raw => raw.HasValue ? new PlatformActorId(raw.Value) : null)
             .HasColumnName("accepted_by_actor_id");
            b.Property(i => i.AcceptedAt).HasColumnName("accepted_at");
            b.HasIndex(i => i.Code).IsUnique().HasDatabaseName("ux_membership_invites_code");
        });

        builder.Entity<MembershipGift>(b =>
        {
            b.ToTable("membership_gifts", "memberships");
            b.HasKey(g => g.Id);
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.Property(g => g.Id)
             .HasConversion(id => id.Value, raw => new MembershipGiftId(raw))
             .HasColumnName("id");
            b.Property(g => g.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(g => g.Code)
             .HasConversion(code => code.Value, raw => GiftCode.Parse(raw))
             .HasColumnName("code")
             .HasMaxLength(GiftCode.Length);
            b.Property(g => g.PlanId).HasColumnName("plan_id");
            b.Property(g => g.PlanName).HasColumnName("plan_name").HasMaxLength(MembershipGift.PlanNameMaxLength);
            b.Property(g => g.PurchaseId).HasColumnName("purchase_id");
            b.Property(g => g.Buyer)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("buyer_actor_id");
            b.Property(g => g.RecipientName).HasColumnName("recipient_name").HasMaxLength(MembershipGift.RecipientNameMaxLength);
            b.Property(g => g.Wish).HasColumnName("wish").HasMaxLength(MembershipGift.WishMaxLength);
            b.Property(g => g.State).HasColumnName("state").HasConversion<string>().HasMaxLength(16);
            b.Property(g => g.IssuedAt).HasColumnName("issued_at");
            b.Property(g => g.ValidUntil).HasColumnName("valid_until");
            b.Property(g => g.ConfirmedBy)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new PlatformActorId(raw.Value) : null)
             .HasColumnName("confirmed_by_actor_id");
            b.Property(g => g.ActivatedBy)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new PlatformActorId(raw.Value) : null)
             .HasColumnName("activated_by_actor_id");
            b.Property(g => g.ActivatedMembershipId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new MembershipId(raw.Value) : null)
             .HasColumnName("activated_membership_id");
            b.Property(g => g.ActivatedAt).HasColumnName("activated_at");
            b.Property(g => g.ExpiredAt).HasColumnName("expired_at");
            b.Property(g => g.RefundedAt).HasColumnName("refunded_at");
            b.Ignore(g => g.DomainEvents);

            b.HasIndex(g => g.Code).IsUnique().HasDatabaseName("ux_membership_gifts_code");
            b.HasIndex(g => g.PurchaseId).IsUnique().HasDatabaseName("ux_membership_gifts_purchase");
            b.HasIndex(nameof(MembershipGift.TenantId), nameof(MembershipGift.State)).HasDatabaseName("ix_membership_gifts_tenant_state");
        });

        // #12603 (D52-X88) — a teacher gift waiting for the money: no tenant, no Order, the plan's terms snapshotted as a sale's are.
        builder.Entity<TeacherGiftOrder>(b =>
        {
            b.ToTable("teacher_gift_orders", "memberships");
            b.HasKey(o => o.Id);
            b.Property(o => o.Id).HasConversion(id => id.Value, raw => new TeacherGiftOrderId(raw)).HasColumnName("id");
            b.Property(o => o.ActorId).HasConversion(id => id.Value, raw => new PlatformActorId(raw)).HasColumnName("actor_id");
            b.Property(o => o.Buyer).HasConversion(id => id.Value, raw => new PlatformActorId(raw)).HasColumnName("buyer_actor_id");
            b.Property(o => o.PlanId).HasConversion(id => id.Value, raw => new MembershipPlanId(raw)).HasColumnName("plan_id");
            b.Property(o => o.PlanName).HasColumnName("plan_name").HasMaxLength(MembershipGift.PlanNameMaxLength);
            b.Property(o => o.VisitCount).HasColumnName("visit_count");
            b.Property(o => o.IsUnlimited).HasColumnName("is_unlimited");
            b.Property(o => o.ValidityDays).HasColumnName("validity_days");
            b.Property(o => o.Scope).HasColumnName("scope").HasConversion<int>();
            b.Property(o => o.PriceKopecks).HasColumnName("price_kopecks");
            b.Property(o => o.ValidMonths).HasColumnName("valid_months");
            b.Property(o => o.RecipientName).HasColumnName("recipient_name").HasMaxLength(MembershipGift.RecipientNameMaxLength);
            b.Property(o => o.Wish).HasColumnName("wish").HasMaxLength(MembershipGift.WishMaxLength);
            b.Property(o => o.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(32);
            b.Property(o => o.OrderedAt).HasColumnName("ordered_at");
            b.Property(o => o.PaidWith).HasColumnName("paid_with").HasConversion<string>().HasMaxLength(16);
            b.Property(o => o.ClosedAt).HasColumnName("closed_at");
            b.Property(o => o.GiftId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new TeacherMembershipGiftId(raw.Value) : null)
             .HasColumnName("gift_id");
            b.Ignore(o => o.ConfirmBy);
            b.Ignore(o => o.DomainEvents);
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.HasIndex(nameof(TeacherGiftOrder.ActorId), nameof(TeacherGiftOrder.Status)).HasDatabaseName("ix_teacher_gift_orders_actor_status");
            b.HasIndex(nameof(TeacherGiftOrder.Buyer)).HasDatabaseName("ix_teacher_gift_orders_buyer");
        });

        // #12603 (DEC-426 item 3) — a gift of a teacher's plan. The code is unique in this table; 128 random bits keep it apart from a space gift's code too.
        builder.Entity<TeacherMembershipGift>(b =>
        {
            b.ToTable("teacher_membership_gifts", "memberships");
            b.HasKey(g => g.Id);
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.Property(g => g.Id)
             .HasConversion(id => id.Value, raw => new TeacherMembershipGiftId(raw))
             .HasColumnName("id");
            b.Property(g => g.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(g => g.Code)
             .HasConversion(code => code.Value, raw => GiftCode.Parse(raw))
             .HasColumnName("code")
             .HasMaxLength(GiftCode.Length);
            b.Property(g => g.PlanId).HasConversion(id => id.Value, raw => new MembershipPlanId(raw)).HasColumnName("plan_id");
            b.Property(g => g.PlanName).HasColumnName("plan_name").HasMaxLength(MembershipGift.PlanNameMaxLength);
            b.Property(g => g.PurchaseId).HasColumnName("purchase_id");
            b.Property(g => g.Buyer)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("buyer_actor_id");
            b.Property(g => g.RecipientName).HasColumnName("recipient_name").HasMaxLength(MembershipGift.RecipientNameMaxLength);
            b.Property(g => g.Wish).HasColumnName("wish").HasMaxLength(MembershipGift.WishMaxLength);
            b.Property(g => g.State).HasColumnName("state").HasConversion<string>().HasMaxLength(16);
            b.Property(g => g.IssuedAt).HasColumnName("issued_at");
            b.Property(g => g.ValidUntil).HasColumnName("valid_until");
            b.Property(g => g.ConfirmedBy)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new PlatformActorId(raw.Value) : null)
             .HasColumnName("confirmed_by_actor_id");
            b.Property(g => g.ActivatedBy)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new PlatformActorId(raw.Value) : null)
             .HasColumnName("activated_by_actor_id");
            b.Property(g => g.ActivatedMembershipId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new MembershipId(raw.Value) : null)
             .HasColumnName("activated_membership_id");
            b.Property(g => g.ActivatedAt).HasColumnName("activated_at");
            b.Property(g => g.ExpiredAt).HasColumnName("expired_at");
            b.Property(g => g.RefundedAt).HasColumnName("refunded_at");
            b.Property(g => g.RefundedWith).HasColumnName("refunded_with").HasConversion<string>().HasMaxLength(16);
            b.Ignore(g => g.DomainEvents);

            b.HasIndex(g => g.Code).IsUnique().HasDatabaseName("ux_teacher_membership_gifts_code");
            b.HasIndex(g => g.PurchaseId).IsUnique().HasDatabaseName("ux_teacher_membership_gifts_purchase");
            b.HasIndex(nameof(TeacherMembershipGift.ActorId), nameof(TeacherMembershipGift.State)).HasDatabaseName("ix_teacher_membership_gifts_actor_state");
        });

        // #9826 — one row per paid extension, keyed by the extension id: the primary key is what makes a second confirmation of the same payment a no-op.
        builder.Entity<MembershipExtensionPayment>(b =>
        {
            b.ToTable("membership_extension_payments", "memberships");
            b.HasKey(p => p.Id);
            b.Property(p => p.Id)
             .HasConversion(id => id.Value, raw => new MembershipExtensionId(raw))
             .HasColumnName("id");
            b.Property(p => p.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(p => p.MembershipId)
             .HasConversion(id => id.Value, raw => new MembershipId(raw))
             .HasColumnName("membership_id");
            b.Property(p => p.AmountKopecks).HasColumnName("amount_kopecks");
            b.Property(p => p.PaidAt).HasColumnName("paid_at");
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.Ignore(p => p.DomainEvents);

            b.HasIndex(nameof(MembershipExtensionPayment.TenantId), nameof(MembershipExtensionPayment.MembershipId))
             .HasDatabaseName("ix_membership_extension_payments_tenant_membership");
        });
    }
}
