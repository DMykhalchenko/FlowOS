// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Conversion;
using FlowOS.Modules.Platform.Domain.Feedback;
using FlowOS.Modules.Platform.Domain.Hiding;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Merges;
using FlowOS.Modules.Platform.Domain.Places;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Billing;
using FlowOS.Modules.Platform.Infrastructure.Tenants;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.EntityFrameworkCore;
using OpenIddict.EntityFrameworkCore.Models;
using System.Text.Json;

namespace FlowOS.Modules.Platform.Infrastructure.Persistence;

// #5325 — the NINE-parameter Identity base, and the last parameter is the whole reason. The short
// `IdentityDbContext<TUser, TRole, TKey>` form resolves to the five-generic user context, which maps no
// passkey entity at all — every other type argument below is exactly the default that form already
// supplied. Identity's EF store detects passkey support by asking the MODEL whether the entity exists
// (`_dbContextSupportsPasskeys`), so with the short form the passkey API compiles, runs, and silently
// stores nothing: a registered passkey would come back as no passkey, with no error anywhere. The
// migration is what makes the table; this line is what makes the model.
public sealed class PlatformDbContext : IdentityDbContext<
    FlowOSUser,
    FlowOSRole,
    Guid,
    IdentityUserClaim<Guid>,
    IdentityUserRole<Guid>,
    IdentityUserLogin<Guid>,
    IdentityRoleClaim<Guid>,
    IdentityUserToken<Guid>,
    IdentityUserPasskey<Guid>>
{
    public PlatformDbContext(DbContextOptions<PlatformDbContext> options) : base(options) { }

    // #5325 — ONE MODEL, whoever built the context.
    //
    // Identity decides whether this context has a passkey entity at all by reading
    // `IdentityOptions.Stores.SchemaVersion` out of the options' APPLICATION SERVICE PROVIDER
    // (`IdentityUserContext.OnModelCreating` → `GetStoreOptions`), not from this class and not from any
    // virtual it exposes. So a context built the app's way gets a version-3 model and a context built
    // from a bare `new DbContextOptionsBuilder<PlatformDbContext>()` — which is how dozens of test
    // fixtures and the design-time factory build it — silently gets a version-1 one.
    //
    // Two models mean two answers to "does this match the migrations". Measured, both directions: 62
    // integration tests died on a half-configured passkey entity, and then 61 died on
    // `PendingModelChangesWarning` because their v1 model no longer matched a snapshot generated from
    // v3. None of them is about passkeys; every one of them is about the model being ambiguous.
    //
    // Supplying the option HERE removes the ambiguity at its source. The test is what the provider
    // ANSWERS, not whether one exists: a fixture that hand-builds a `ServiceCollection` with
    // `AddDbContext` and no Identity has a perfectly good application service provider that simply has
    // no `IdentityOptions` in it, and that reads as version 1 exactly like having none. The app's own
    // provider already answers version 3 (`PlatformInfrastructureExtensions`), so it is never replaced
    // — which matters, because the model is not the only thing resolved through it.
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        base.OnConfiguring(optionsBuilder);

        var applicationServices = optionsBuilder.Options.FindExtension<CoreOptionsExtension>()?.ApplicationServiceProvider;
        var declared = applicationServices?.GetService<IOptions<IdentityOptions>>()?.Value.Stores.SchemaVersion;

        if (declared is null || declared < IdentitySchemaVersions.Version3)
            optionsBuilder.UseApplicationServiceProvider(IdentitySchemaFallback);
    }

    private static readonly IServiceProvider IdentitySchemaFallback =
        new ServiceCollection()
            .Configure<IdentityOptions>(options => options.Stores.SchemaVersion = IdentitySchemaVersions.Version3)
            .BuildServiceProvider();


    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<PlaceCharacteristics> PlaceCharacteristics => Set<PlaceCharacteristics>();
    public DbSet<PrivacyRequest> PrivacyRequests => Set<PrivacyRequest>();
    public DbSet<DataExportPackage> DataExportPackages => Set<DataExportPackage>();
    public DbSet<ConversionLead> ConversionLeads => Set<ConversionLead>();
    public DbSet<FeedbackSubmission> FeedbackSubmissions => Set<FeedbackSubmission>();
    public DbSet<FlowOS.Modules.Platform.Domain.Releases.ReleasePublication> ReleasePublications => Set<FlowOS.Modules.Platform.Domain.Releases.ReleasePublication>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<BillingPaymentMethod> BillingPaymentMethods => Set<BillingPaymentMethod>();
    public DbSet<DocumentSigningRequest> DocumentSigningRequests => Set<DocumentSigningRequest>();
    public DbSet<ProcessedBillingCallback> ProcessedBillingCallbacks => Set<ProcessedBillingCallback>();
    public DbSet<PhoneVerificationCode> PhoneVerificationCodes => Set<PhoneVerificationCode>();
    public DbSet<SubjectHiding> SubjectHidings => Set<SubjectHiding>();
    public DbSet<FlowOS.Modules.Platform.Domain.SignInProviders.SignInProviderVerification> SignInProviderVerifications => Set<FlowOS.Modules.Platform.Domain.SignInProviders.SignInProviderVerification>();
    public DbSet<FlowOS.Modules.Platform.Domain.SearchEngines.SearchAnnouncement> SearchAnnouncements => Set<FlowOS.Modules.Platform.Domain.SearchEngines.SearchAnnouncement>();
    public DbSet<AccountMerge> AccountMerges => Set<AccountMerge>();
    public DbSet<FlowOS.Modules.Platform.Domain.Access.SpaceMember> SpaceMembers => Set<FlowOS.Modules.Platform.Domain.Access.SpaceMember>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: true);

        builder.UseOpenIddict();

        // Identity/OpenIddict tables carry no explicit schema by default, unlike every other
        // entity in this context (all pinned to "platform"/"public" via ToTable). An unqualified
        // table name is resolved by Postgres search_path at execution time, not by the model — and
        // this database's default search_path ("$user", public) checks a schema named "flowos"
        // before "public" for a role also named "flowos". A stray "flowos" schema (created for the
        // outbox table) silently shadowed these tables for every unqualified query (#3797). Pinning
        // them explicitly makes EF always generate schema-qualified SQL, independent of search_path.
        builder.Entity<FlowOSUser>().ToTable("AspNetUsers", "public");
        builder.Entity<FlowOSRole>().ToTable("AspNetRoles", "public");
        builder.Entity<IdentityUserRole<Guid>>().ToTable("AspNetUserRoles", "public");
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("AspNetUserClaims", "public");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("AspNetUserLogins", "public");
        builder.Entity<IdentityRoleClaim<Guid>>().ToTable("AspNetRoleClaims", "public");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("AspNetUserTokens", "public");
        builder.Entity<IdentityUserPasskey<Guid>>().ToTable("AspNetUserPasskeys", "public");
        builder.Entity<OpenIddictEntityFrameworkCoreApplication>().ToTable("OpenIddictApplications", "public");
        builder.Entity<OpenIddictEntityFrameworkCoreAuthorization>().ToTable("OpenIddictAuthorizations", "public");
        builder.Entity<OpenIddictEntityFrameworkCoreScope>().ToTable("OpenIddictScopes", "public");
        builder.Entity<OpenIddictEntityFrameworkCoreToken>().ToTable("OpenIddictTokens", "public");

        builder.Entity<FlowOSUser>(b =>
        {
            b.Property(u => u.TenantId)
             .HasConversion(
                 id => id == null ? (Guid?)null : id.Value.Value,
                 raw => raw == null ? (TenantId?)null : new TenantId(raw.Value))
             .HasColumnName("tenant_id");
            b.Property(u => u.CreatedAtUtc)
             .HasColumnName("created_at_utc")
             .HasDefaultValueSql("now()")
             .ValueGeneratedOnAdd();
            b.HasIndex(u => u.CreatedAtUtc);
            b.Property(u => u.Attribution)
             .HasColumnName("attribution")
             .HasColumnType("jsonb")
             .HasConversion(
                 v => v == null ? null : System.Text.Json.JsonSerializer.Serialize(v, (System.Text.Json.JsonSerializerOptions?)null),
                 v => string.IsNullOrEmpty(v) ? (AttributionInfo?)null : System.Text.Json.JsonSerializer.Deserialize<AttributionInfo?>(v, (System.Text.Json.JsonSerializerOptions?)null));
            // #2666 — the person's face. A media KEY, not a URL: the store owns how it is served
            // (`/media/{ref}`), so the row survives the storage moving.
            b.Property(u => u.AvatarRef)
             .HasColumnName("avatar_ref")
             .HasMaxLength(512);
            // #4789 — nullable SocialMediaLink VO, same conversion shape as Tenant.BillingContactEmail
            // above: additive-only, no verification semantics.
            // #5135 — the email is optional now, so Identity's RequireUniqueEmail is off (see
            // PlatformInfrastructureExtensions for why it HAD to be). Uniqueness moves here, filtered:
            // two accounts may both have no email, and no two may share one. Identity's own index on
            // NormalizedEmail is non-unique, so this adds the constraint rather than replacing it.
            b.HasIndex(u => u.NormalizedEmail)
             .IsUnique()
             .HasFilter("\"NormalizedEmail\" IS NOT NULL")
             .HasDatabaseName("ix_aspnetusers_normalized_email_unique");
            // #5423 — presence marks an account the platform itself operates. Indexed FILTERED, because
            // the only question ever asked of it is "which accounts are internal": every people-listing
            // read calls IInternalActorDirectory, and without this the answer is a sequential scan of
            // every user on the platform to find a handful of rows. The filter keeps the index the size
            // of the answer rather than the size of the table.
            b.Property(u => u.InternalAccountReason)
             .HasColumnName("internal_account_reason")
             .HasMaxLength(256);
            b.HasIndex(u => u.InternalAccountReason)
             .HasFilter("internal_account_reason IS NOT NULL")
             .HasDatabaseName("ix_aspnetusers_internal_account_reason");
            // #5976 / DEC-141 — an OPERATOR's lock. Kind is stored as its NAME, not its ordinal: nothing
            // reads it by number, and a name survives a reorder that an ordinal would silently relabel.
            // Both columns are NULL for every unlocked account, which is almost every row.
            b.Property(u => u.OperatorLockKind)
             .HasColumnName("operator_lock_kind")
             .HasConversion<string>()
             .HasMaxLength(32);
            b.Property(u => u.OperatorLockReason)
             .HasColumnName("operator_lock_reason")
             .HasMaxLength(512);
            // #10222 / DEC-401 — the review account's expiry; NULL for every ordinary account, which is every row but the
            // few an admin marks. Presence is the status, so there is no second column and no index to maintain.
            b.Property(u => u.ReviewAccountExpiresAt)
             .HasColumnName("review_account_expires_at");
            b.Property(u => u.SocialMediaLink)
             .HasConversion(
                 link => link == null ? null : link.Value.Value,
                 raw => string.IsNullOrEmpty(raw) ? (SocialMediaLink?)null : SocialMediaLink.Create(raw))
             .HasColumnName("social_media_link")
             .HasMaxLength(2048);
            // #5619 — the offer's 7-day re-show floor, on the account so it survives a device change.
            b.Property(u => u.PasskeyOfferDismissedUntil)
             .HasColumnName("passkey_offer_dismissed_until");
            // #8764 — when «Що нового» was last opened; the account screen counts the changelog entries after it.
            b.Property(u => u.WhatsNewViewedAt)
             .HasColumnName("whats_new_viewed_at");
            b.Property(u => u.AcceptedTermsVersion)
             .HasColumnName("accepted_terms_version");
            b.Property(u => u.AcceptedPolicyVersion)
             .HasColumnName("accepted_policy_version");
            b.Property(u => u.DocumentsAcceptedAtUtc)
             .HasColumnName("documents_accepted_at");
            // DEC-432 / D52-X63k — the way the account was created with (Google / Facebook for an e-mail key). Stored as the NAME, so the
            // enum's order never relabels a row.
            b.Property(u => u.SignedUpWith)
             .HasConversion<string>()
             .HasMaxLength(32)
             .HasColumnName("signed_up_with");
            // #5975, action A / DEC-137 §4 — presence means this row was the RETIRED side of a merge.
            b.Property(u => u.RetiredByMergeId)
             .HasColumnName("retired_by_merge_id");
            // #7005 / DEC-137 §9 — an empty duplicate that released its keys without a merge.
            b.Property(u => u.KeysReleasedByActionId)
             .HasColumnName("keys_released_by_action_id");
            // DEC-303 (#7556) — presence means the person's account was erased by an executed deletion request.
            b.Property(u => u.DeletedAtUtc)
             .HasColumnName("deleted_at_utc");
            b.Ignore(u => u.IsDeleted);
        });

        builder.Entity<Tenant>(b =>
        {
            b.ToTable("tenants", "platform");
            b.HasKey(t => t.Id);
            b.Property(t => t.Id)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("id");
            b.Property(t => t.Name).HasColumnName("name").HasMaxLength(Tenant.MaxNameLength);
            b.Property(t => t.Slug).HasColumnName("slug").HasMaxLength(100);
            b.Property(t => t.Status).HasColumnName("status");
            b.Property(t => t.SuspensionDisplayReason).HasColumnName("suspension_display_reason").HasMaxLength(32).HasConversion<string>().HasDefaultValue(SuspensionDisplayReason.NotSpecified);
            b.Property(t => t.TimeZoneId).HasColumnName("time_zone_id").HasMaxLength(64)
             .HasDefaultValue(Tenant.DefaultTimeZoneId);
            b.Property(t => t.StreetAddress).HasColumnName("street_address").HasMaxLength(500);
            b.Property(t => t.AddressLocality).HasColumnName("address_locality").HasMaxLength(200);
            b.Property(t => t.AddressDistrict).HasColumnName("address_district").HasMaxLength(Tenant.MaxAddressDistrictLength);
            b.Property(t => t.AddressNote).HasColumnName("address_note").HasMaxLength(Tenant.MaxAddressNoteLength);
            // A complex property, not an owned entity or a JSON document: the pair stays two plain
            // columns, so promoting it to a value object (#3532) is a change in the domain only and
            // the #3519 migration still describes this table exactly.
            b.ComplexProperty(t => t.Coordinates, c =>
            {
                c.Property(x => x.Latitude).HasColumnName("latitude");
                c.Property(x => x.Longitude).HasColumnName("longitude");
            });
            b.Property(t => t.Telephone).HasColumnName("telephone").HasMaxLength(50);
            b.Property(t => t.GoogleBusinessProfileUrl).HasColumnName("google_business_profile_url").HasMaxLength(2048);
            b.Property(t => t.BookingOpensAtUtc).HasColumnName("booking_opens_at_utc");
            // #5621 — .HasDefaultValue() alone makes EF Core treat this as store-generated-on-add: when
            // the CLR value equals the type's default (0), EF omits the column from the INSERT and lets
            // the SQL default (4) apply — silently turning a deliberate SetCancellationWindowHours(0)
            // (cancellable right up to class start) into 4 on every insert (caught live by
            // TenantCancellationWindowPersistenceTests.ZeroWindow_RoundTrips). .ValueGeneratedNever()
            // overrides that: EF always sends the entity's actual value, and the SQL default (still set by
            // the migration) only ever applies to a row nothing but raw SQL inserted.
            b.Property(t => t.CancellationWindowHours).HasColumnName("cancellation_window_hours")
             .HasDefaultValue(Tenant.DefaultCancellationWindowHours)
             .ValueGeneratedNever();
            // D52-X90 / #7677 — same trap as above for a value that is never 0 here, but the column keeps the SQL default for rows raw SQL inserts.
            b.Property(t => t.LowAttendanceWarningHours).HasColumnName("low_attendance_warning_hours")
             .HasDefaultValue(Tenant.DefaultLowAttendanceWarningHours)
             .ValueGeneratedNever();
            // #6957 / DEC-165 — format persisted as a string, like ScheduleSlot.Format.
            b.Property(t => t.DefaultClassFormat).HasColumnName("default_class_format").HasMaxLength(16).HasConversion<string>();
            // DEC-229 item 1 — persisted by ordinal (explicit values on the enums). ValueGeneratedNever for the
            // same reason as CancellationWindowHours above: the default is 0, which is a real value (Studio /
            // Rental), and a store-generated column would let EF drop it from the INSERT.
            b.Property(t => t.PremisesKind).HasColumnName("premises_kind").HasDefaultValue(PremisesKind.Studio).ValueGeneratedNever();
            b.Property(t => t.OperatingMode).HasColumnName("operating_mode").HasDefaultValue(OperatingMode.Rental).ValueGeneratedNever();
            b.Property(t => t.DefaultMinBookings).HasColumnName("default_min_bookings");
            b.Property(t => t.DefaultMinBookingsHoursBefore).HasColumnName("default_min_bookings_hours_before");
            b.Property(t => t.DefaultRemindBelow).HasColumnName("default_remind_below");
            b.Property(t => t.DefaultMeetingLink).HasColumnName("default_meeting_link").HasMaxLength(MeetingLink.MaxLength);
            // #4086 — the studio's brand mark. A media KEY, not a URL, for the same reason as
            // FlowOSUser.AvatarRef above: the store owns how it is served (`/media/{ref}`), so the row
            // survives the storage moving. Same 512 length for the same opaque-key shape.
            b.Property(t => t.LogoRef).HasColumnName("logo_ref").HasMaxLength(512);
            // Nullable Email VO, same conversion shape as FeedbackSubmission.Email above.
            b.Property(t => t.BillingContactEmail)
             .HasConversion(
                 email => email == null ? null : email.Value.Value,
                 raw => string.IsNullOrEmpty(raw) ? (Email?)null : Email.Create(raw))
             .HasColumnName("billing_contact_email")
             .HasMaxLength(320);
            // #5447 — nullable StudioAbout VO, same conversion shape as BillingContactEmail above.
            // Free text with the VO's own bound, so the column length and StudioAbout.MaxLength are
            // one number in two places on purpose: the database refuses what the aggregate refuses.
            b.Property(t => t.About)
             .HasConversion(
                 about => about == null ? null : about.Value.Text,
                 raw => string.IsNullOrEmpty(raw) ? (StudioAbout?)null : new StudioAbout(raw))
             .HasColumnName("about")
             .HasMaxLength(StudioAbout.MaxLength);
            // #7439, DEC-259 — the accent as its `#rrggbb` text; the ink and the ratio are derived, never stored. Every stored value passed the aggregate's AA check on the way in,
            // so reading it back parses what is already known to be readable. Null = not chosen (the default colour), so the column is additive and needs no backfill.
            b.Property(t => t.Accent)
             .HasConversion(
                 accent => accent == null ? null : accent.Value.Hex,
                 raw => string.IsNullOrEmpty(raw) ? (TenantAccent?)null : TenantAccent.Parse(raw))
             .HasColumnName("accent_hex")
             .HasMaxLength(7);
            // #5499 — the studio's own accounts elsewhere, same jsonb shape as PractitionerProfile's
            // SocialLinks column (#5514). The network is written BY NAME, never by ordinal: a name
            // survives a member being inserted into SocialNetwork's canon order, an ordinal would
            // silently relabel every stored row.
            var socialProp = b.Property(t => t.SocialLinks)
             .HasConversion(
                 links => JsonSerializer.Serialize(
                     links.Select(l => new { Network = l.Network.ToString(), l.Url }).ToArray()),
                 json => DeserializeSocialLinks(json))
             .HasColumnName("social_links")
             .HasColumnType("jsonb");
            socialProp.Metadata.SetValueComparer(new ValueComparer<IReadOnlyCollection<SocialLink>>(
                (a, b) => a != null && b != null && a.SequenceEqual(b),
                v => v.Aggregate(0, (h, l) => HashCode.Combine(h, l.GetHashCode())),
                v => (IReadOnlyCollection<SocialLink>)v.ToList()));
            // #5501 — the studio's own curated gallery, same jsonb-of-keys shape as
            // PractitionerProfileConfiguration.Gallery: a list of opaque media refs, not owned entities.
            var galleryProp = b.Property(t => t.Gallery)
             .HasConversion(
                 gallery => System.Text.Json.JsonSerializer.Serialize(
                     gallery.Select(g => g.Key).ToArray(), (System.Text.Json.JsonSerializerOptions?)null),
                 json => (IReadOnlyCollection<MediaRef>)(System.Text.Json.JsonSerializer.Deserialize<List<string>>(
                     json, (System.Text.Json.JsonSerializerOptions?)null) ?? new List<string>())
                     .Where(k => !string.IsNullOrWhiteSpace(k)).Select(MediaRef.From).ToList())
             .HasColumnName("gallery")
             .HasColumnType("jsonb");
            galleryProp.Metadata.SetValueComparer(new ValueComparer<IReadOnlyCollection<MediaRef>>(
                (a, c) => a != null && c != null && a.SequenceEqual(c),
                v => v.Aggregate(0, (h, g) => HashCode.Combine(h, g.GetHashCode())),
                v => (IReadOnlyCollection<MediaRef>)v.ToList()));
            // D52-G1, DEC-424: the cover's point (see PractitionerProfileConfiguration).
            b.Property(t => t.CoverFocusX).HasColumnName("cover_focus_x").HasDefaultValue(0.5).ValueGeneratedNever();
            b.Property(t => t.CoverFocusY).HasColumnName("cover_focus_y").HasDefaultValue(0.5).ValueGeneratedNever();
            b.Ignore(t => t.DomainEvents);
            b.HasIndex(t => t.Slug).IsUnique().HasDatabaseName("ix_tenants_slug");
        });

        builder.Entity<PlaceCharacteristics>(b =>
        {
            b.ToTable("place_characteristics", "platform");
            b.HasKey(p => p.TenantId);
            b.Property(p => p.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            // #10379 / DEC-409 — the grid operator's outage queue; null = not declared (and so no outage line for a class here).
            b.Property(p => p.PowerOutageQueue)
             .HasColumnName("power_outage_queue")
             .HasMaxLength(FlowOS.Modules.Platform.Domain.Places.PlaceCharacteristics.MaxPowerOutageQueueLength);
            var disciplinesWelcomedProp = b.Property(p => p.DisciplinesWelcomed)
             .HasColumnName("disciplines_welcomed")
             .HasColumnType("jsonb")
             .HasConversion(
                 v => System.Text.Json.JsonSerializer.Serialize(v, (System.Text.Json.JsonSerializerOptions?)null),
                 v => (IReadOnlyList<string>)(System.Text.Json.JsonSerializer.Deserialize<List<string>>(v, (System.Text.Json.JsonSerializerOptions?)null) ?? new List<string>()));
            // Value comparer so EF tracks element-level edits (a converted collection without one is
            // compared by reference → updates can be missed). Mirrors PractitionerProfile.Disciplines.
            disciplinesWelcomedProp.Metadata.SetValueComparer(new ValueComparer<IReadOnlyList<string>>(
                (a, c) => a != null && c != null && a.SequenceEqual(c),
                v => v.Aggregate(0, (h, s) => HashCode.Combine(h, s.GetHashCode())),
                v => (IReadOnlyList<string>)v.ToList()));
            // ADR-0027 / D48 — amenities are stored as jsonb through flat stored shapes, because the domain
            // value objects have private constructors; reading rehydrates without re-validating (see Rehydrate).
            var amenitiesProp = b.Property(p => p.Amenities)
             .HasColumnName("amenities")
             .HasColumnType("jsonb")
             .HasConversion(
                 v => System.Text.Json.JsonSerializer.Serialize(
                     v.Select(StoredAmenity.FromDomain).ToList(),
                     (System.Text.Json.JsonSerializerOptions?)null),
                 v => (IReadOnlyList<PlaceAmenity>)(System.Text.Json.JsonSerializer
                     .Deserialize<List<StoredAmenity>>(v, (System.Text.Json.JsonSerializerOptions?)null) ?? new List<StoredAmenity>())
                     .Select(StoredAmenity.ToDomain)
                     .ToList());
            amenitiesProp.Metadata.SetValueComparer(new ValueComparer<IReadOnlyList<PlaceAmenity>>(
                (a, c) => a != null && c != null && a.SequenceEqual(c),
                v => v.Aggregate(0, (h, s) => HashCode.Combine(h, s.GetHashCode())),
                v => (IReadOnlyList<PlaceAmenity>)v.ToList()));
            var ownAmenitiesProp = b.Property(p => p.OwnAmenities)
             .HasColumnName("own_amenities")
             .HasColumnType("jsonb")
             .HasConversion(
                 v => System.Text.Json.JsonSerializer.Serialize(
                     v.Select(a => new StoredOwnAmenity(a.Text, a.Group)).ToList(),
                     (System.Text.Json.JsonSerializerOptions?)null),
                 v => (IReadOnlyList<OwnAmenity>)(System.Text.Json.JsonSerializer
                     .Deserialize<List<StoredOwnAmenity>>(v, (System.Text.Json.JsonSerializerOptions?)null) ?? new List<StoredOwnAmenity>())
                     .Select(a => OwnAmenity.Rehydrate(a.Text, a.Group))
                     .ToList());
            ownAmenitiesProp.Metadata.SetValueComparer(new ValueComparer<IReadOnlyList<OwnAmenity>>(
                (a, c) => a != null && c != null && a.SequenceEqual(c),
                v => v.Aggregate(0, (h, s) => HashCode.Combine(h, s.GetHashCode())),
                v => (IReadOnlyList<OwnAmenity>)v.ToList()));
            // #7344 / D16-S3 — «Поруч», stored like the amenities: a flat shape in jsonb, the kind and the place word by NAME, and a row
            // already stored before the column existed reads as empty (the column is NOT NULL DEFAULT '[]').
            var nearbyProp = b.Property(p => p.Nearby)
             .HasColumnName("nearby")
             .HasColumnType("jsonb")
             .HasConversion(
                 v => System.Text.Json.JsonSerializer.Serialize(
                     v.Select(StoredNearby.FromDomain).ToList(),
                     (System.Text.Json.JsonSerializerOptions?)null),
                 v => (IReadOnlyList<PlaceNearby>)(System.Text.Json.JsonSerializer
                     .Deserialize<List<StoredNearby>>(v, (System.Text.Json.JsonSerializerOptions?)null) ?? new List<StoredNearby>())
                     .Select(StoredNearby.ToDomain)
                     .OfType<PlaceNearby>()
                     .ToList());
            nearbyProp.Metadata.SetValueComparer(new ValueComparer<IReadOnlyList<PlaceNearby>>(
                (a, c) => a != null && c != null && a.SequenceEqual(c),
                v => v.Aggregate(0, (h, s) => HashCode.Combine(h, s.GetHashCode())),
                v => (IReadOnlyList<PlaceNearby>)v.ToList()));
            nearbyProp.HasDefaultValueSql("'[]'::jsonb");
            // #10444 / D19-S3 — the keys of the line under the name, an ordered list of at most two; a row stored before the column reads as empty.
            var underNameProp = b.Property(p => p.UnderNameKeys)
             .HasColumnName("under_name_keys")
             .HasColumnType("jsonb")
             .HasConversion(
                 v => System.Text.Json.JsonSerializer.Serialize(v, (System.Text.Json.JsonSerializerOptions?)null),
                 v => (IReadOnlyList<string>)(System.Text.Json.JsonSerializer.Deserialize<List<string>>(v, (System.Text.Json.JsonSerializerOptions?)null) ?? new List<string>()));
            underNameProp.Metadata.SetValueComparer(new ValueComparer<IReadOnlyList<string>>(
                (a, c) => a != null && c != null && a.SequenceEqual(c),
                v => v.Aggregate(0, (h, s) => HashCode.Combine(h, s.GetHashCode())),
                v => (IReadOnlyList<string>)v.ToList()));
            underNameProp.HasDefaultValueSql("'[]'::jsonb");
            b.Ignore(p => p.DomainEvents);
        });

        builder.Entity<PrivacyRequest>(b =>
        {
            b.ToTable("privacy_requests", "platform");
            b.HasKey(r => r.Id);
            b.Property(r => r.Id)
             .HasConversion(id => id.Value, raw => new PrivacyRequestId(raw))
             .HasColumnName("id");
            b.Property(r => r.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(r => r.RequestType).HasColumnName("request_type").HasConversion<string>().HasMaxLength(32);
            b.Property(r => r.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(32);
            b.Property(r => r.RequestedAtUtc).HasColumnName("requested_at_utc");
            b.Property(r => r.ResolvedBy).HasColumnName("resolved_by").HasMaxLength(256);
            b.Property(r => r.ResolvedAtUtc).HasColumnName("resolved_at_utc");
            b.Property(r => r.ResolutionNote).HasColumnName("resolution_note").HasMaxLength(1000);
            b.Property(r => r.ArtifactReference).HasColumnName("artifact_reference").HasMaxLength(2048);
            // #3915 — null on every pre-existing row, and that is the correct value for them: nobody was
            // told about a request that predates the #3883 consumers. No backfill.
            b.Property(r => r.AdministratorsAlertedAtUtc).HasColumnName("administrators_alerted_at_utc");
            // #4621 — null on every pre-existing row, and correct for them: a request that has never been
            // escalated is exactly what the escalation sweep is looking for, whatever its age. No backfill.
            b.Property(r => r.EscalatedAtUtc).HasColumnName("escalated_at_utc");
            b.Property(r => r.SpacesRemindedAtUtc).HasColumnName("spaces_reminded_at_utc");
            b.Ignore(r => r.DomainEvents);
            // #13591 / ADR-0029 — two writers of one request (two «Нагадати простору» presses, a cancel against a reminder): the loser re-reads.
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();

            // DEC-303 (#7556) — the steps of the request, one jsonb document. Null/empty on every pre-existing row, which is the right
            // reading of a request that predates the steps: none was done.
            b.Ignore(r => r.Steps);
            // The field, not the property: a complex collection needs an IList, and the aggregate hands out a read-only view.
            b.ComplexCollection<List<PrivacyRequestStep>, PrivacyRequestStep>("_steps", steps =>
            {
                steps.ToJson("steps");
                steps.IsRequired(false);
                // By NAME, as the enum says: a step kind is never renumbered, and a reader of the document sees what the step was.
                steps.Property(x => x.Kind).HasConversion<string>();
            });

            // INV-PRIV-001 — at most one Requested request per (ActorId, RequestType); the
            // application handler checks this too, this index is the DB-level backstop.
            b.HasIndex(nameof(PrivacyRequest.ActorId), nameof(PrivacyRequest.RequestType))
             .IsUnique()
             .HasFilter("status = 'Requested'")
             .HasDatabaseName("uq_privacy_requests_actor_type_pending");
        });

        // #5147 — DEC-117's SMS reserve channel. IPlatformGlobal, not IPlatformOwned: the subject is a
        // PHONE NUMBER, not a person — the registration door sends one before any FlowOSUser exists.
        builder.Entity<PhoneVerificationCode>(b =>
        {
            b.ToTable("phone_verification_codes", "platform");
            b.HasKey(c => c.Id);
            b.Property(c => c.Id).HasColumnName("id");
            b.Property(c => c.Phone)
             .HasConversion(phone => phone.Value, raw => AccountPhoneKey.Create(raw))
             .HasColumnName("phone")
             .HasMaxLength(20);
            b.Property(c => c.Code).HasColumnName("code").HasMaxLength(6);
            // #5413 — string, not the default int/ordinal mapping: this column has no prior stored
            // history to preserve ordinal positions for, and a string needs no append-only discipline
            // as further purposes are added (AGENTS.md's enum-persistence rule).
            b.Property(c => c.Purpose)
             .HasConversion<string>()
             .HasColumnName("purpose")
             .HasMaxLength(32);
            b.Property(c => c.CreatedAtUtc).HasColumnName("created_at_utc");
            b.Property(c => c.ExpiresAtUtc).HasColumnName("expires_at_utc");
            b.Property(c => c.ConsumedAtUtc).HasColumnName("consumed_at_utc");
            b.Property(c => c.AttemptCount).HasColumnName("attempt_count");

            // #8829 / ADR-0029 — xmin-backed optimistic concurrency. Verify does AttemptCount++ on an in-memory copy and saves; with no row
            // version, N parallel guesses each loaded the same count, each added one and the last write won, so a burst of N requests tested
            // N codes for ONE counted attempt (measured: 20 parallel wrong guesses, ceiling 5, stored count 4-5). The shadow property
            // redirects EF's row-version check to Postgres's own `xmin` (no real column): the loser's save is refused and it re-reads.
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();

            // FindLatestAsync filters by (Phone, Purpose) and orders by CreatedAtUtc DESC — the one
            // query this table exists to serve (#5413 added Purpose to the key so two flows can hold
            // independent live codes for the same phone number).
            b.HasIndex(nameof(PhoneVerificationCode.Phone), nameof(PhoneVerificationCode.Purpose), nameof(PhoneVerificationCode.CreatedAtUtc))
             .HasDatabaseName("ix_phone_verification_codes_phone_purpose_created_at");
        });

        // DEC-139 §1 (#6043): one row per person, keyed by the actor itself — a second row for one person
        // cannot exist. Platform-owned (DEC-011 (only its InstructorAssignment part is DEC-031's)): no tenant column. Version is an ordinary column the aggregate
        // increments AND the concurrency token: SubjectHidingChanged carries it and consumers order by it, so two
        // writers reading the same version must not both save — the loser's UPDATE matches no row and fails.
        // DEC-321 (#7585): the platform flag «verified» of an outside sign-in provider — one row per provider, keyed by it.
        builder.Entity<FlowOS.Modules.Platform.Domain.SignInProviders.SignInProviderVerification>(b =>
        {
            b.ToTable("sign_in_provider_verifications", "platform");
            b.HasKey(v => v.Provider);
            b.Property(v => v.Provider).HasConversion<string>().HasMaxLength(32).HasColumnName("provider");
            b.Property(v => v.IsVerified).HasColumnName("is_verified");
            b.Property(v => v.Reason).HasMaxLength(FlowOS.Modules.Platform.Domain.SignInProviders.SignInProviderVerification.MaxReasonLength).HasColumnName("reason");
            b.Property(v => v.ChangedAtUtc).HasColumnName("changed_at_utc");
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
        });

        // #13859 — what was announced to the search engines, one row per public address.
        builder.Entity<FlowOS.Modules.Platform.Domain.SearchEngines.SearchAnnouncement>(b =>
        {
            b.ToTable("search_announcements", "platform");
            b.HasKey(a => a.Path);
            b.Property(a => a.Path).HasMaxLength(FlowOS.Modules.Platform.Domain.SearchEngines.SearchAnnouncement.MaxPathLength).HasColumnName("path");
            b.Property(a => a.ContentModifiedAtUtc).HasColumnName("content_modified_at_utc");
            b.Property(a => a.AnnouncedAtUtc).HasColumnName("announced_at_utc");
        });

        builder.Entity<SubjectHiding>(b =>
        {
            b.ToTable("subject_hidings", "platform");
            b.HasKey(h => h.ActorId);
            b.Property(h => h.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(h => h.CatalogueHiddenAtUtc).HasColumnName("catalogue_hidden_at_utc");
            b.Property(h => h.CatalogueHiddenBy)
             .HasConversion(id => id == null ? (Guid?)null : id.Value.Value, raw => raw == null ? (PlatformActorId?)null : new PlatformActorId(raw.Value))
             .HasColumnName("catalogue_hidden_by");
            b.Property(h => h.CatalogueDisplayReason).HasMaxLength(FlowOS.Modules.Platform.Domain.Hiding.HidingRules.MaxDisplayReasonLength).HasColumnName("catalogue_display_reason");
            b.Property(h => h.AccountLockedAtUtc).HasColumnName("account_locked_at_utc");
            b.Property(h => h.AccountLockedBy)
             .HasConversion(id => id == null ? (Guid?)null : id.Value.Value, raw => raw == null ? (PlatformActorId?)null : new PlatformActorId(raw.Value))
             .HasColumnName("account_locked_by");
            b.Property(h => h.Version).HasColumnName("version").IsConcurrencyToken();
            b.Ignore(h => h.IsCatalogueHidden);
            b.Ignore(h => h.IsAccountLocked);
            b.Ignore(h => h.EffectiveLevel);
            b.Ignore(h => h.DomainEvents);
        });

        // #4617 — the automated answer to a DataExport request. Platform-scoped like the request it
        // answers (DEC-011): the subject is a person, and the dossier spans every tenant that person takes
        // part in, so there is no tenant that owns it.
        builder.Entity<DataExportPackage>(b =>
        {
            b.ToTable("data_export_packages", "platform");
            b.HasKey(p => p.Id);
            b.Property(p => p.Id)
             .HasConversion(id => id.Value, raw => new DataExportPackageId(raw))
             .HasColumnName("id");
            b.Property(p => p.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(p => p.PrivacyRequestId)
             .HasConversion(id => id.Value, raw => new PrivacyRequestId(raw))
             .HasColumnName("privacy_request_id");
            // A STRING enum, matching its sibling PrivacyRequestStatus and the guarantee
            // DataExportPackageStatus' own header states. Persisted by ordinal it would be append-only and
            // would silently relabel stored rows the day a member was inserted.
            b.Property(p => p.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(32);
            // The opaque storage key, never a URL — same shape and length as the media keys above.
            b.Property(p => p.ArtifactRef).HasColumnName("artifact_ref").HasMaxLength(512);
            b.Property(p => p.RequestedAtUtc).HasColumnName("requested_at_utc");
            b.Property(p => p.BuiltAtUtc).HasColumnName("built_at_utc");
            b.Property(p => p.DeliveredAtUtc).HasColumnName("delivered_at_utc");
            b.Property(p => p.FailureReason).HasColumnName("failure_reason").HasMaxLength(1000);

            // The delivery link: a nullable complex property, the same shape as Subscription.Discount
            // above. Absent means "not built yet, nothing to hand over", never a zero-value link — which
            // matters more here than there, because a zero-value link is one with no token, already
            // expired and already exhausted, and DataExportPackage.Build refuses exactly that.
            //
            // Every column is nullable BECAUSE the link as a whole is optional, the token included. That
            // is why DataExportDeliveryLink.Matches guards a null token rather than assuming the mapping
            // rules one out: the guard is what turns a half-written row into a flat 404 instead of a 500
            // out of the download endpoint.
            b.ComplexProperty(p => p.DeliveryLink, link =>
            {
                link.Property(x => x.Token).HasColumnName("link_token").HasMaxLength(64);
                link.Property(x => x.ExpiresAtUtc).HasColumnName("link_expires_at_utc");
                link.Property(x => x.MaxUses).HasColumnName("link_max_uses");
                link.Property(x => x.UseCount).HasColumnName("link_use_count");
                link.Property(x => x.LastUsedAtUtc).HasColumnName("link_last_used_at_utc");
            });

            b.Ignore(p => p.DomainEvents);

            // ConsumeLink is a read-modify-write of the use count, so two simultaneous downloads can both
            // read UseCount = 4, both pass the budget check and both write 5 — overspending the ruled
            // budget of five and under-counting the access audit trail. A shadow uint row-version is
            // Npgsql's convention for redirecting storage to PostgreSQL's own `xmin` system column (no
            // real column is created): the UPDATE becomes conditional on the row being unchanged since it
            // was read, and the loser gets a DbUpdateConcurrencyException instead of silently double-
            // spending. Same contract as TelegramLinkCode (#2591).
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();

            // At most one package per request — the rule DataExportPackage.Begin cannot see on its own.
            // The assembling handler checks first; this is the hard backstop, because DataExportRequested
            // is delivered at least once and two concurrent deliveries would otherwise each begin one and
            // leave the actor with two assembled dossiers and two live links.
            b.HasIndex(nameof(DataExportPackage.PrivacyRequestId))
             .IsUnique()
             .HasDatabaseName("uq_data_export_packages_privacy_request");
        });

        // #12717 — a device a person signed in from (DEC-337 item 5). Platform-owned: an actor, no tenant. The id is never stored, only its hash.
        builder.Entity<FlowOS.Modules.Platform.Domain.Identity.KnownDevice>(b =>
        {
            b.ToTable("known_devices", "platform");
            b.HasKey(d => d.Id);
            b.Property(d => d.Id).HasColumnName("id");
            b.Property(d => d.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(d => d.DeviceHash).HasColumnName("device_hash").HasMaxLength(FlowOS.Modules.Platform.Domain.Identity.KnownDevice.DeviceHashLength);
            b.Property(d => d.Label).HasColumnName("label").HasMaxLength(FlowOS.Modules.Platform.Domain.Identity.KnownDevice.MaxLabelLength);
            // A STRING: the enum's numbering is then not a storage contract.
            b.Property(d => d.Way).HasColumnName("way").HasConversion<string>().HasMaxLength(32);
            // Required mapping hygiene, not an opt-out: the outbox interceptor reads the events off the instance.
            b.Ignore(d => d.DomainEvents);
            b.Property(d => d.FirstSeenAt).HasColumnName("first_seen_at");
            b.Property(d => d.LastSeenAt).HasColumnName("last_seen_at");
            b.HasIndex(d => new { d.ActorId, d.DeviceHash }).IsUnique().HasDatabaseName("uq_known_devices_actor_device");
            // The retention sweep deletes by age; without this it scans the whole table each tick.
            b.HasIndex(d => d.LastSeenAt).HasDatabaseName("ix_known_devices_last_seen_at");
        });

        // ADR-0032 / #11867 — a person's native-shell session. Platform-owned: an actor, no tenant. The device id is never stored, only its hash.
        builder.Entity<FlowOS.Modules.Platform.Domain.Identity.DeviceSession>(b =>
        {
            b.ToTable("device_sessions", "platform");
            b.HasKey(d => d.Id);
            b.Property(d => d.Id).HasColumnName("id");
            b.Property(d => d.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(d => d.ClientId).HasColumnName("client_id").HasMaxLength(FlowOS.Modules.Platform.Domain.Identity.DeviceSession.MaxClientIdLength);
            b.Property(d => d.DeviceHash).HasColumnName("device_hash").HasMaxLength(FlowOS.Modules.Platform.Domain.Identity.FirstPartySecret.HashLength);
            b.Property(d => d.Label).HasColumnName("label").HasMaxLength(FlowOS.Modules.Platform.Domain.Identity.DeviceSession.MaxLabelLength);
            b.Property(d => d.SecurityStamp).HasColumnName("security_stamp").HasMaxLength(128);
            b.Property(d => d.GrantedAt).HasColumnName("granted_at");
            b.Property(d => d.LastUsedAt).HasColumnName("last_used_at");
            b.Property(d => d.RevokedAt).HasColumnName("revoked_at");
            // A STRING: the enum's numbering is then not a storage contract.
            b.Property(d => d.RevokeReason).HasColumnName("revoke_reason").HasConversion<string>().HasMaxLength(32);
            // Required mapping hygiene, not an opt-out: the outbox interceptor reads the events off the instance.
            b.Ignore(d => d.DomainEvents);
            // «My devices» lists a person's live sessions; the erase of an account deletes by person.
            b.HasIndex(d => new { d.ActorId, d.RevokedAt }).HasDatabaseName("ix_device_sessions_actor_revoked");
        });

        // ADR-0032 / #11867 — one row per issued token, found by the hash of the presented value. The xmin token makes the rotation of a refresh token
        // atomic: of two requests that spend the same one, one save is refused and is then read as a reuse (ADR-0032 §3).
        builder.Entity<FlowOS.Modules.Platform.Domain.Identity.FirstPartyToken>(b =>
        {
            b.ToTable("first_party_tokens", "platform");
            b.HasKey(t => t.Id);
            b.Property(t => t.Id).HasColumnName("id");
            b.Property(t => t.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(t => t.SessionId).HasColumnName("session_id");
            b.Property(t => t.Kind).HasColumnName("kind").HasConversion<string>().HasMaxLength(16);
            b.Property(t => t.Hash).HasColumnName("hash").HasMaxLength(FlowOS.Modules.Platform.Domain.Identity.FirstPartySecret.HashLength);
            b.Property(t => t.ExpiresAt).HasColumnName("expires_at");
            b.Property(t => t.RotatedAt).HasColumnName("rotated_at");
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.HasOne<FlowOS.Modules.Platform.Domain.Identity.DeviceSession>().WithMany().HasForeignKey(t => t.SessionId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(t => t.Hash).IsUnique().HasDatabaseName("uq_first_party_tokens_hash");
            b.HasIndex(t => t.SessionId).HasDatabaseName("ix_first_party_tokens_session");
            b.HasIndex(t => t.ActorId).HasDatabaseName("ix_first_party_tokens_actor");
        });

        // ADR-0032 / #11867 — the code the system browser carries back to the shell: one use, 60 seconds, the hash only. The xmin token makes
        // «one use» true under a race: of two requests redeeming the same code, one save is refused.
        builder.Entity<FlowOS.Modules.Platform.Domain.Identity.FirstPartyAuthorizationCode>(b =>
        {
            b.ToTable("first_party_authorization_codes", "platform");
            b.HasKey(c => c.Id);
            b.Property(c => c.Id).HasColumnName("id");
            b.Property(c => c.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(c => c.ClientId).HasColumnName("client_id").HasMaxLength(FlowOS.Modules.Platform.Domain.Identity.DeviceSession.MaxClientIdLength);
            b.Property(c => c.RedirectUri).HasColumnName("redirect_uri").HasMaxLength(512);
            b.Property(c => c.CodeChallenge).HasColumnName("code_challenge").HasMaxLength(FlowOS.Modules.Platform.Domain.Identity.FirstPartyAuthorizationCode.ChallengeLength);
            b.Property(c => c.SecurityStamp).HasColumnName("security_stamp").HasMaxLength(128);
            b.Property(c => c.Hash).HasColumnName("hash").HasMaxLength(FlowOS.Modules.Platform.Domain.Identity.FirstPartySecret.HashLength);
            b.Property(c => c.ExpiresAt).HasColumnName("expires_at");
            b.Property(c => c.UsedAt).HasColumnName("used_at");
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.HasIndex(c => c.Hash).IsUnique().HasDatabaseName("uq_first_party_authorization_codes_hash");
            b.HasIndex(c => c.ExpiresAt).HasDatabaseName("ix_first_party_authorization_codes_expires_at");
            b.HasIndex(c => c.ActorId).HasDatabaseName("ix_first_party_authorization_codes_actor");
        });

        builder.Entity<PlatformAdminLookupAudit>(b =>
        {
            b.ToTable("platform_admin_lookup_audits", "platform");
            b.HasKey(a => a.Id);
            b.Property(a => a.Id).HasColumnName("id");
            b.Property(a => a.Operator).HasColumnName("operator").HasMaxLength(PlatformAdminLookupAudit.MaxOperatorLength);
            // A STRING, not the ordinal: the enum's numbering is then not a storage contract.
            b.Property(a => a.Kind).HasColumnName("kind").HasConversion<string>().HasMaxLength(32);
            b.Property(a => a.MatchCount).HasColumnName("match_count");
            b.PrimitiveCollection(a => a.MatchedAccountIds).HasColumnName("matched_account_ids").HasColumnType("uuid[]");
            b.Property(a => a.OccurredAtUtc).HasColumnName("occurred_at_utc");
            // The retention sweep deletes by age; without this it scans the whole table each tick.
            b.HasIndex(a => a.OccurredAtUtc).HasDatabaseName("ix_platform_admin_lookup_audits_occurred_at");
        });

        // ADR-0022 (#5971) — the central operator audit trail. Platform-scoped: an ActorId, no TenantId;
        // SubjectStudioId is a plain uuid REFERENCE (see OperatorAuditEntry for why it is not a TenantId).
        builder.Entity<OperatorAuditEntry>(b =>
        {
            b.ToTable("operator_audit_entries", "platform");
            b.HasKey(e => e.Id);
            b.Property(e => e.Id).HasColumnName("id");
            b.Property(e => e.ActorId).HasColumnName("actor_id")
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw));
            b.Property(e => e.LegacyActor).HasColumnName("legacy_actor").HasMaxLength(OperatorAuditEntry.MaxLegacyActorLength);
            b.Property(e => e.Action).HasColumnName("action").HasMaxLength(OperatorAuditEntry.MaxActionLength);
            // A STRING, not the ordinal: the enum's numbering is then not a storage contract.
            b.Property(e => e.SubjectKind).HasColumnName("subject_kind").HasConversion<string>().HasMaxLength(32);
            b.Property(e => e.SubjectId).HasColumnName("subject_id");
            b.Property(e => e.SubjectStudioId).HasColumnName("subject_studio_id");
            b.Property(e => e.Reason).HasColumnName("reason").HasMaxLength(OperatorAuditEntry.MaxReasonLength);
            b.Property(e => e.SearchTerm).HasColumnName("search_term").HasMaxLength(OperatorAuditEntry.MaxSearchTermLength);
            b.Property(e => e.CorrelationId).HasColumnName("correlation_id").HasMaxLength(OperatorAuditEntry.MaxCorrelationIdLength);
            b.Property(e => e.SourceEventId).HasColumnName("source_event_id");
            b.Property(e => e.OccurredAtUtc).HasColumnName("occurred_at_utc");
            // DEC-306 — «було → стало» per field, one jsonb document; null on every entry that predates it.
            b.Ignore(e => e.Changes);
            b.ComplexCollection<List<OperatorAuditFieldChange>, OperatorAuditFieldChange>("_changes", c =>
            {
                c.ToJson("changes");
                c.IsRequired(false);
            });
            // The retention sweep deletes by age and the audit log lists newest first.
            b.HasIndex(e => e.OccurredAtUtc).HasDatabaseName("ix_operator_audit_entries_occurred_at");
            b.HasIndex(e => new { e.ActorId, e.OccurredAtUtc }).HasDatabaseName("ix_operator_audit_entries_actor");
            b.HasIndex(e => new { e.SubjectStudioId, e.OccurredAtUtc }).HasDatabaseName("ix_operator_audit_entries_studio");
            // At-least-once outbox delivery (the cross-module bridge) must not become two entries: a redelivery
            // of the same source event hits this index instead of writing a second row.
            b.HasIndex(e => e.SourceEventId).IsUnique().HasFilter("source_event_id IS NOT NULL")
             .HasDatabaseName("uq_operator_audit_entries_source_event");
        });

        // #5975, action A / DEC-137 — one row per operator-initiated account merge. Platform-owned
        // (IPlatformOwned): ActorId is the OPERATOR who initiated it, not either account merged.
        builder.Entity<AccountMerge>(b =>
        {
            b.ToTable("account_merges", "platform");
            b.HasKey(m => m.Id);
            b.Property(m => m.Id).HasColumnName("id");
            b.Property(m => m.ActorId).HasColumnName("actor_id")
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw));
            b.Property(m => m.SurvivorAccountId).HasColumnName("survivor_account_id");
            b.Property(m => m.RetiredAccountId).HasColumnName("retired_account_id");
            b.Property(m => m.Reason).HasColumnName("reason").HasMaxLength(OperatorAuditEntry.MaxReasonLength);
            // A STRING, not the ordinal (AGENTS.md's enum-persistence rule): this column has no prior
            // stored history and there is no reason to bet on member order as more values are added.
            b.Property(m => m.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(32);
            b.Property(m => m.StartedAtUtc).HasColumnName("started_at_utc");
            b.Property(m => m.CompletedAtUtc).HasColumnName("completed_at_utc");
            b.Ignore(m => m.DomainEvents);

            // identity_repair.merge_in_progress's backstop: HasMergeInProgressAsync checks this in the
            // application, this index is the hard concurrency floor against a genuine double-submit.
            b.HasIndex(m => new { m.SurvivorAccountId, m.RetiredAccountId, m.Status })
             .HasDatabaseName("ix_account_merges_pair_status");
        });

        // DEC-257 / #7435 — who owns and who administers a space. Roles and statuses are strings: a new value never renumbers a stored row.
        builder.Entity<FlowOS.Modules.Platform.Domain.Access.SpaceMember>(b =>
        {
            b.ToTable("space_members", "platform");
            b.HasKey(m => m.Id);
            b.Property(m => m.Id).HasColumnName("id");
            b.Property(m => m.TenantId).HasColumnName("tenant_id")
             .HasConversion(id => id.Value, raw => new TenantId(raw));
            b.Property(m => m.ActorId).HasColumnName("actor_id")
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw));
            b.Property(m => m.Role).HasColumnName("role").HasConversion<string>().HasMaxLength(16);
            b.Property(m => m.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(16);
            b.Property(m => m.InvitedBy).HasColumnName("invited_by")
             .HasConversion(id => id == null ? (Guid?)null : id.Value.Value, raw => raw == null ? (PlatformActorId?)null : new PlatformActorId(raw.Value));
            b.Property(m => m.CreatedAtUtc).HasColumnName("created_at_utc");
            b.Property(m => m.JoinedAtUtc).HasColumnName("joined_at_utc");
            b.Property(m => m.OwnershipOfferedBy).HasColumnName("ownership_offered_by")
             .HasConversion(id => id == null ? (Guid?)null : id.Value.Value, raw => raw == null ? (PlatformActorId?)null : new PlatformActorId(raw.Value));
            b.Property(m => m.OwnershipOfferedAtUtc).HasColumnName("ownership_offered_at_utc");
            b.Ignore(m => m.GrantsAccess);
            b.Ignore(m => m.DomainEvents);
            // ADR-0029 — Invited → Active is a transition; two concurrent accepts or an accept racing a removal must not both win.
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();

            // One row per person per space; the one-owner rule's floor is a partial unique index, the application checks first.
            b.HasIndex(m => new { m.TenantId, m.ActorId }).IsUnique().HasDatabaseName("uq_space_members_tenant_actor");
            b.HasIndex(m => m.TenantId).IsUnique().HasFilter("role = 'Owner'").HasDatabaseName("uq_space_members_one_owner");
            b.HasIndex(m => m.TenantId, "uq_space_members_one_ownership_offer").IsUnique().HasFilter("ownership_offered_at_utc IS NOT NULL")
             .HasDatabaseName("uq_space_members_one_ownership_offer");
            b.HasIndex(m => m.ActorId).HasDatabaseName("ix_space_members_actor");
        });

        builder.Entity<ConversionLead>(b =>
        {
            b.ToTable("conversion_leads", "platform");
            b.HasKey(l => l.Id);
            b.Property(l => l.Id)
             .HasConversion(id => id.Value, raw => new ConversionLeadId(raw))
             .HasColumnName("id");
            // #7575 — the space's name since the board's form (the column was `name`, a person's name, before it).
            b.Property(l => l.SpaceName).HasColumnName("space_name").HasMaxLength(ConversionLead.MaxSpaceNameLength);
            // Email is a validated, normalized (lower-cased) VO — stored values are always parseable, so the
            // reverse conversion's Email.Create cannot throw on read. Null for a lead from the board's form (#7575).
            b.Property(l => l.Email)
             .HasConversion(email => email == null ? null : email.Value.Value, raw => raw == null ? (Email?)null : Email.Create(raw))
             .HasColumnName("email")
             .HasMaxLength(ConversionLead.MaxEmailLength);
            b.Property(l => l.Role).HasColumnName("role").HasConversion<string>().HasMaxLength(16);
            // One column: a normalised phone and a Telegram handle never collide (a handle starts with '@'), so the
            // kind is read back from the value and the dedupe key is a plain (contact, lower(city)).
            b.Property(l => l.Contact)
             .HasConversion(
                 c => c == null ? null : c.Value.Value,
                 raw => raw == null
                     ? (LeadContact?)null
                     : LeadContact.Restore(raw.StartsWith('@') ? LeadContactKind.Telegram : LeadContactKind.Phone, raw))
             .HasColumnName("contact")
             .HasMaxLength(LeadContact.MaxLength);
            b.Property(l => l.City).HasColumnName("city").HasMaxLength(ConversionLead.MaxCityLength);
            b.Property(l => l.Discipline).HasColumnName("discipline").HasMaxLength(ConversionLead.MaxDisciplineLength);
            b.Property(l => l.Attribution)
             .HasColumnName("attribution")
             .HasColumnType("jsonb")
             .HasConversion(
                 v => v == null ? null : System.Text.Json.JsonSerializer.Serialize(v, (System.Text.Json.JsonSerializerOptions?)null),
                 v => string.IsNullOrEmpty(v) ? (AttributionInfo?)null : System.Text.Json.JsonSerializer.Deserialize<AttributionInfo?>(v, (System.Text.Json.JsonSerializerOptions?)null));
            b.Property(l => l.SubmittedAtUtc).HasColumnName("submitted_at_utc");
            // #4076 — the terminal state. Default 'Unanswered' matches every pre-existing row: nobody had
            // answered a lead before this column existed, which is exactly what an untouched old row means.
            b.Property(l => l.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(32)
             .HasDefaultValue(ConversionLeadStatus.Unanswered);
            // #6022 — an actor id, not a display name; see FeedbackSubmission.ResolvedBy below for the
            // same conversion shape and the migration that blanked the pre-existing free-text values.
            b.Property(l => l.ResolvedBy)
             .HasConversion(id => id == null ? (Guid?)null : id.Value.Value, raw => raw == null ? (PlatformActorId?)null : new PlatformActorId(raw.Value))
             .HasColumnName("resolved_by");
            b.Property(l => l.ResolvedAtUtc).HasColumnName("resolved_at_utc");
            // #7588 — the step «Перенесли розклад», a mark and not a state.
            b.Property(l => l.ScheduleMovedAtUtc).HasColumnName("schedule_moved_at_utc");
            b.Ignore(l => l.IsOpen);
            b.Ignore(l => l.DomainEvents);

            // (Email, City) dedupe backstop is a FUNCTIONAL unique index on (email, lower(city)) — created
            // via raw SQL in the migration, because a lower(city) expression index cannot be expressed in the
            // EF fluent API. It is deliberately absent from the model here so the model/snapshot stay
            // consistent with what EF can represent; the migration owns it. Case-insensitive so it matches the
            // handler's case-insensitive dedupe check (a concurrent "Kyiv"/"kyiv" race is caught here too).
        });

        builder.Entity<FlowOS.Modules.Platform.Domain.Releases.ReleasePublication>(b =>
        {
            b.ToTable("release_publications", "platform");
            b.HasKey(p => p.Id);
            b.Property(p => p.Id)
             .HasConversion(id => id.Value, raw => new FlowOS.Modules.Platform.Domain.Releases.ReleasePublicationId(raw))
             .HasColumnName("id");
            b.Property(p => p.WindowId).HasColumnName("window_id").HasMaxLength(16).IsRequired();
            b.Property(p => p.Announced).HasColumnName("announced");
            b.Property(p => p.PublishedAtUtc).HasColumnName("published_at_utc");
            // One publication per window: a restart or a second instance cannot publish a window twice, and
            // the loser of a race fails here rather than announcing it again.
            b.HasIndex(p => p.WindowId).IsUnique();
            b.Ignore(p => p.DomainEvents);
        });

        builder.Entity<FeedbackSubmission>(b =>
        {
            b.ToTable("feedback_submissions", "platform");
            b.HasKey(f => f.Id);
            b.Property(f => f.Id)
             .HasConversion(id => id.Value, raw => new FeedbackSubmissionId(raw))
             .HasColumnName("id");
            b.Property(f => f.Name).HasColumnName("name").HasMaxLength(FeedbackSubmission.MaxNameLength);
            // Email is optional here (unlike ConversionLead) — no dedupe key needs it, so a null stays null.
            b.Property(f => f.Email)
             .HasConversion(
                 email => email == null ? null : email.Value.Value,
                 raw => string.IsNullOrEmpty(raw) ? (Email?)null : Email.Create(raw))
             .HasColumnName("email")
             .HasMaxLength(FeedbackSubmission.MaxEmailLength);
            b.Property(f => f.Message).HasColumnName("message").HasMaxLength(FeedbackSubmission.MaxMessageLength);
            b.Property(f => f.Attribution)
             .HasColumnName("attribution")
             .HasColumnType("jsonb")
             .HasConversion(
                 v => v == null ? null : System.Text.Json.JsonSerializer.Serialize(v, (System.Text.Json.JsonSerializerOptions?)null),
                 v => string.IsNullOrEmpty(v) ? (AttributionInfo?)null : System.Text.Json.JsonSerializer.Deserialize<AttributionInfo?>(v, (System.Text.Json.JsonSerializerOptions?)null));
            b.Property(f => f.SubmittedAtUtc).HasColumnName("submitted_at_utc");
            // DEC-328 — the type, the context the system adds and the reply channel. Both enums are stored by NAME (like Status), and
            // a row from before they existed reads back as Unspecified through the column default.
            b.Property(f => f.Kind).HasColumnName("kind").HasConversion<string>().HasMaxLength(32)
             .HasDefaultValue(FeedbackKind.Unspecified);
            b.Property(f => f.Screen).HasColumnName("screen").HasMaxLength(FeedbackSubmission.MaxScreenLength);
            b.Property(f => f.AppVersion).HasColumnName("app_version").HasMaxLength(FeedbackSubmission.MaxAppVersionLength);
            b.Property(f => f.TraceId).HasColumnName("trace_id").HasMaxLength(FeedbackSubmission.MaxTraceIdLength);
            b.Property(f => f.ReplyChannel).HasColumnName("reply_channel").HasConversion<string>().HasMaxLength(32)
             .HasDefaultValue(FeedbackReplyChannel.Unspecified);
            b.Property(f => f.RepliedAtUtc).HasColumnName("replied_at_utc");
            b.Property(f => f.ContextSpaceId).HasColumnName("context_space_id");
            // #11550: the support thread the report's text went into — a bare id, no foreign key into another module; the operator's thread reads the report by it.
            b.Property(f => f.SupportThreadId).HasColumnName("support_thread_id");
            b.HasIndex(f => f.SupportThreadId).HasDatabaseName("ix_feedback_submissions_support_thread");
            b.Property(f => f.HandOverAllowed).HasColumnName("hand_over_allowed").HasDefaultValue(false);
            b.Property(f => f.HandedOverAtUtc).HasColumnName("handed_over_at_utc");
            b.Ignore(f => f.EffectiveReplyChannel);
            // The number told to the sender: an identity column, so the database hands out the next one and numbers the rows that exist.
            b.Property(f => f.Number).HasColumnName("number").UseIdentityByDefaultColumn().ValueGeneratedOnAdd();
            b.HasIndex(f => f.Number).IsUnique();
            // #6975 / DEC-160 — the opt-in submitter reach-back id (see FeedbackSubmission.SubmittedBy). Same
            // PlatformActorId<->Guid? conversion as ResolvedBy below; a plain nullable column, no FK to any
            // identity table — this names who to notify (#6977), it does not own the row.
            b.Property(f => f.SubmittedBy)
             .HasConversion(id => id == null ? (Guid?)null : id.Value.Value, raw => raw == null ? (PlatformActorId?)null : new PlatformActorId(raw.Value))
             .HasColumnName("submitted_by");
            // #5981 — the operator's state. Default 'New' matches every pre-existing row: nobody had taken a
            // message into work before this column existed, which is exactly what an untouched old row means.
            b.Property(f => f.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(32)
             .HasDefaultValue(FeedbackSubmissionStatus.New);
            // #6022 — an actor id, not a display name (DEC-137 §7: no raw phone/email/Telegram id in an
            // operator-attributed field). The migration that changed this column's type blanked the
            // pre-existing rows: they held Identity.Name (a phone or an email for a phone-keyed account),
            // which is not a PlatformActorId and cannot be recovered into one.
            b.Property(f => f.ResolvedBy)
             .HasConversion(id => id == null ? (Guid?)null : id.Value.Value, raw => raw == null ? (PlatformActorId?)null : new PlatformActorId(raw.Value))
             .HasColumnName("resolved_by");
            b.Property(f => f.ResolvedAtUtc).HasColumnName("resolved_at_utc");
            // #6969 — the FlowOS issue number the operator linked; null on every pre-existing row.
            b.Property(f => f.LinkedIssueNumber).HasColumnName("linked_issue_number");
            // Start and Resolve are read-modify-write on Status: without a row version, an operator who loaded
            // a message as New could Start it AFTER another operator resolved it, silently putting a resolved
            // message back into the open queue with ResolvedBy still set. A shadow uint row-version is Npgsql's
            // convention for PostgreSQL's own `xmin` (no real column): the UPDATE becomes conditional on the row
            // being unchanged since it was read, and the loser gets a DbUpdateConcurrencyException. Same
            // contract as TelegramLinkCode (#2591); the repository turns it into feedback.invalid_transition.
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.Ignore(f => f.DomainEvents);

            // No dedupe index: unlike ConversionLead, there is no natural key (email is optional and not
            // unique-worthy) — every valid submission is its own row.
        });

        builder.Entity<Subscription>(b =>
        {
            b.ToTable("subscriptions", "platform");
            b.HasKey(s => s.Id);
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion(); // ADR-0029 / #12370
            b.Property(s => s.Id)
             .HasConversion(id => id.Value, raw => new SubscriptionId(raw))
             .HasColumnName("id");
            b.Property(s => s.CheckoutOrderId).HasColumnName("checkout_order_id").HasMaxLength(128);
            b.Property(s => s.CheckoutClientId).HasColumnName("checkout_client_id").HasMaxLength(CheckoutVisitor.MaxIdLength);
            b.Property(s => s.CheckoutSessionId).HasColumnName("checkout_session_id").HasMaxLength(CheckoutVisitor.MaxIdLength);
            b.Property(s => s.CheckoutAdConsent).HasColumnName("checkout_ad_consent");
            b.Property(s => s.CheckoutBuyerId)
             .HasConversion(id => id!.Value.Value, raw => new PlatformActorId(raw))
             .HasColumnName("checkout_buyer_id");
            // The discriminated subject (studio TenantId / practitioner PlatformActorId) — a Kind + an
            // opaque Guid, NOT a foreign key into either identity (anti-capture; no join to a tenant table).
            b.ComplexProperty(s => s.Subject, sb =>
            {
                sb.Property(x => x.Kind).HasColumnName("subject_kind");
                sb.Property(x => x.Id).HasColumnName("subject_id");
            });
            // Plan / Status / Period stored by ORDINAL (append-only enums), like Tenant.Status — never as
            // strings. Period is the billing cadence bought (DEC-093, #4531) — read by every renewal.
            b.Property(s => s.Plan).HasColumnName("plan");
            b.Property(s => s.Status).HasColumnName("status");
            b.Property(s => s.Period).HasColumnName("period");
            b.Property(s => s.StartedAt).HasColumnName("started_at");
            b.Property(s => s.TrialEndsAt).HasColumnName("trial_ends_at");
            b.Property(s => s.PendingExtensionPeriod).HasColumnName("pending_extension_period");
            b.Property(s => s.CurrentPeriodEndsAt).HasColumnName("current_period_ends_at");
            b.Property(s => s.CancelledAt).HasColumnName("cancelled_at");
            // #4482 — the subject asked to leave; access continues until the existing period-end fields say
            // it's over, then the finalize sweep calls Cancel(). No separate effective-at column needed.
            b.Property(s => s.CancelRequested).HasColumnName("cancel_requested");
            // #3180 — the dunning counter and the next-charge clock the renewal scheduler reads.
            b.Property(s => s.DunningAttempt).HasColumnName("dunning_attempt");
            b.Property(s => s.NextChargeAt).HasColumnName("next_charge_at");
            // #5985/DEC-140 — an operator-paused retry schedule (reversible hold) and the once-only trial
            // extension marker. See Subscription.StopDunning/ExtendTrial for why each exists.
            b.Property(s => s.DunningHeldAt).HasColumnName("dunning_held_at");
            b.Property(s => s.TrialExtended).HasColumnName("trial_extended");
            // DEC-320 — the one «відстрочка» of a case of non-payment, and the marker that an operator (not billing) suspended the row.
            b.Property(s => s.GraceUntil).HasColumnName("grace_until");
            b.Property(s => s.GraceGrantedInCase).HasColumnName("grace_granted_in_case");
            b.Property(s => s.SuspendedByOperator).HasColumnName("suspended_by_operator");
            // #3212 — the in-flight-charge marker: a non-null ChargeInitiatedAt excludes the row from the
            // due-for-charge sweep, and PendingChargeOrderId is the stable order_id reused across a retry.
            b.Property(s => s.ChargeInitiatedAt).HasColumnName("charge_initiated_at");
            b.Property(s => s.PendingChargeOrderId).HasColumnName("pending_charge_order_id").HasMaxLength(200);
            // #5192 — the acquirer's OWN reference for the same in-flight charge (Monobank's invoiceId).
            // Null on LiqPay and on any Monobank charge armed before this column existed.
            b.Property(s => s.PendingChargeAcquirerReference).HasColumnName("pending_charge_acquirer_reference").HasMaxLength(200);
            // #3180b — the attached card-on-file. A plain id column, NOT an FK: BillingPaymentMethod is a
            // separate aggregate (independent lifecycle), referenced by id like Booking.MembershipId.
            b.Property(s => s.PaymentMethodId).HasColumnName("payment_method_id")
             .HasConversion(new ValueConverter<BillingPaymentMethodId, Guid>(id => id.Value, raw => new BillingPaymentMethodId(raw)));
            // #4537 — the optional discount (100% = comp). A nullable complex property: absent means "no
            // discount, pay list price", never a zero-value row.
            b.ComplexProperty(s => s.Discount, db =>
            {
                db.Property(x => x.PercentOff).HasColumnName("discount_percent_off");
                db.Property(x => x.Reason).HasColumnName("discount_reason").HasMaxLength(500);
                db.Property(x => x.RemainingPeriods).HasColumnName("discount_remaining_periods");
            });
            // #4890 — the offer editions accepted at purchase, and the order the accepting payment settles
            // under. TermsAcceptanceOrderId is deliberately a SECOND order column beside pending_charge_order_id:
            // that one is in-flight lifecycle state and gets cleared, this one is evidence and never does.
            b.Property(s => s.TermsAcceptedAt).HasColumnName("terms_accepted_at");
            b.Property(s => s.TermsAcceptanceOrderId).HasColumnName("terms_acceptance_order_id").HasMaxLength(200);
            // A child TABLE rather than a complex property, because a subscription accepts SEVERAL documents
            // (offer + refund policy today, more later) and a third one must not cost a migration per column.
            // Kind is stored as a STRING — see AcceptedLegalDocumentKind on why this enum is the one exception
            // to this context's store-enums-by-ordinal rule.
            b.OwnsMany(s => s.AcceptedTerms, ab =>
            {
                ab.ToTable("subscription_accepted_terms", "platform");
                ab.WithOwner().HasForeignKey("subscription_id");
                ab.Property<int>("id").ValueGeneratedOnAdd();
                ab.HasKey("id");
                ab.Property(x => x.Kind).HasColumnName("kind").HasConversion<string>().HasMaxLength(50);
                ab.Property(x => x.DocumentId).HasColumnName("document_id");
                ab.Property(x => x.Version).HasColumnName("version");
                ab.Property(x => x.EffectiveFrom).HasColumnName("effective_from");
                // #5364 — which CONTRACT this acceptance belongs to. A subject that lapses and resubscribes
                // concludes a second one, potentially under a newer edition, and both records are kept.
                ab.Property(x => x.AcceptanceOrderId).HasColumnName("acceptance_order_id").HasMaxLength(200);
                ab.Property(x => x.AcceptedAt).HasColumnName("accepted_at");
                ab.Property(x => x.AcceptedBy).HasColumnName("accepted_by")
                  .HasConversion(id => id == null ? (Guid?)null : id.Value.Value, raw => raw == null ? (PlatformActorId?)null : new PlatformActorId(raw.Value));
                // One row per kind per CONTRACT — the aggregate refuses a duplicate kind within an
                // acceptance, this is the hard backstop, and it is what makes "which offer edition did this
                // buyer accept for this purchase" a single answer rather than a list to disambiguate. It was
                // keyed on (subscription_id, kind) until #5364, which is precisely what made a second
                // acceptance unstorable and so kept a lapsed subject from ever buying again.
                ab.HasIndex("subscription_id", nameof(AcceptedLegalDocument.AcceptanceOrderId), nameof(AcceptedLegalDocument.Kind)).IsUnique();
            });
            b.Navigation(s => s.AcceptedTerms).HasField("_acceptedTerms").UsePropertyAccessMode(PropertyAccessMode.Field);
            // A projection over the collection above, not a second one: the terms of the CURRENT contract.
            // EF would otherwise try to map it as its own navigation and fail to find a relationship (#5364).
            b.Ignore(s => s.CurrentAcceptedTerms);
            // #5163 — invoices issued for the no-acquirer, bank-transfer settlement path (ADR-0020). Its
            // own explicit Id (not a shadow int like AcceptedLegalDocument's) because a later confirmation
            // must be able to name WHICH invoice it resolves.
            b.OwnsMany(s => s.Invoices, ib =>
            {
                ib.ToTable("subscription_invoices", "platform");
                ib.WithOwner().HasForeignKey("subscription_id");
                ib.HasKey(x => x.Id);
                ib.Property(x => x.Id)
                  .HasConversion(id => id.Value, raw => new SubscriptionInvoiceId(raw))
                  .HasColumnName("id");
                ib.Property(x => x.Reference).HasColumnName("reference").HasMaxLength(200);
                ib.Property(x => x.AmountKopecks).HasColumnName("amount_kopecks");
                ib.Property(x => x.Period).HasColumnName("period");
                ib.Property(x => x.IssuedAt).HasColumnName("issued_at");
                ib.Property(x => x.Status).HasColumnName("status");
                ib.Property(x => x.ConfirmedBy).HasColumnName("confirmed_by").HasMaxLength(200);
                ib.Property(x => x.ConfirmedAt).HasColumnName("confirmed_at");
            });
            b.Navigation(s => s.Invoices).HasField("_invoices").UsePropertyAccessMode(PropertyAccessMode.Field);
            // #12828 — one row per charge the acquirer took; the unique index is the backstop against two deliveries of one order.
            b.OwnsMany(s => s.Charges, cb =>
            {
                cb.ToTable("subscription_charges", "platform");
                cb.WithOwner().HasForeignKey("subscription_id");
                cb.HasKey(x => x.Id);
                cb.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
                cb.Property(x => x.OrderId).HasColumnName("order_id").HasMaxLength(200);
                cb.Property(x => x.Purpose).HasColumnName("purpose").HasConversion<string>().HasMaxLength(20);
                cb.Property(x => x.AmountKopecks).HasColumnName("amount_kopecks");
                cb.Property(x => x.RecordedAt).HasColumnName("recorded_at");
                cb.Property(x => x.RefundedKopecks).HasColumnName("refunded_kopecks");
                cb.Property(x => x.RefundedAt).HasColumnName("refunded_at");
                cb.HasIndex("subscription_id", nameof(SubscriptionCharge.OrderId)).IsUnique();
            });
            b.Navigation(s => s.Charges).HasField("_charges").UsePropertyAccessMode(PropertyAccessMode.Field);
            // #6036 — who signs, captured once per subscription and snapshotted into each
            // DocumentSigningRequest.Signer at request time. Nullable complex property, same shape as
            // Discount above: absent means "not collected yet", never a blank-string row.
            b.ComplexProperty(s => s.SignerIdentity, gb =>
            {
                gb.Property(x => x.FullName).HasColumnName("signer_full_name").HasMaxLength(300);
                gb.Property(x => x.Role).HasColumnName("signer_role").HasConversion<string>().HasMaxLength(50);
                gb.Property(x => x.TaxIdentifier).HasColumnName("signer_tax_identifier").HasMaxLength(20);
            });
            b.Ignore(s => s.DomainEvents);

            // One subscription per subject (#3175) — a UNIQUE index on (subject_kind, subject_id). Created
            // via raw SQL in the migration, not the fluent API: EF cannot HasIndex a COMPLEX-property's
            // columns by name, exactly as ConversionLead's functional index is left to the migration above.
            // The application also checks the repository first; this index is the hard concurrency backstop.
        });

        // #3180b — the platform-billing card-on-file. A SEPARATE table from the client→studio Payments
        // module's stored_payment_methods: its own token type, its own provider credential, never joined.
        builder.Entity<BillingPaymentMethod>(b =>
        {
            b.ToTable("billing_payment_methods", "platform");
            b.HasKey(m => m.Id);
            b.Property(m => m.Id)
             .HasConversion(id => id.Value, raw => new BillingPaymentMethodId(raw))
             .HasColumnName("id");
            // Same discriminated subject as Subscription — a Kind + an opaque Guid, not an FK.
            b.ComplexProperty(m => m.Subject, sb =>
            {
                sb.Property(x => x.Kind).HasColumnName("subject_kind");
                sb.Property(x => x.Id).HasColumnName("subject_id");
            });
            b.Property(m => m.Provider).HasColumnName("provider"); // ordinal, append-only
            // The opaque recurring token, stored as its string value (at-rest encryption is an
            // infrastructure concern layered on later); redacted in memory, matched by TokenHash.
            b.Property(m => m.Token).HasColumnName("token")
             .HasConversion(t => t.Value, raw => new RecurringToken(raw));
            b.Property(m => m.TokenHash).HasColumnName("token_hash");
            b.ComplexProperty(m => m.Display, db =>
            {
                db.Property(x => x.Brand).HasColumnName("card_brand");
                db.Property(x => x.Last4).HasColumnName("card_last4");
            });
            b.Property(m => m.Status).HasColumnName("status"); // ordinal, append-only
            b.Property(m => m.SavedAt).HasColumnName("saved_at");
            b.Property(m => m.SavedBy).HasColumnName("saved_by")
             .HasConversion(id => id == null ? (Guid?)null : id.Value.Value, raw => raw == null ? (PlatformActorId?)null : new PlatformActorId(raw.Value));
            b.HasIndex(m => m.SavedBy).HasDatabaseName("ix_billing_payment_methods_saved_by");
            b.Property(m => m.RevokedAt).HasColumnName("revoked_at");
            b.Ignore(m => m.DomainEvents);
            // A subject has at most one active card-on-file at a time; the unique lookup is by TokenHash.
            b.HasIndex(m => m.TokenHash).HasDatabaseName("ix_billing_payment_methods_token_hash");
        });

        // #5356/#4507 — the qualified-signature workflow aggregate (DEC-125, marker-less). Several rows
        // exist per subject over time (one licence contract, N period Acts), so there is no subject-unique
        // index here the way subscriptions/billing_payment_methods have one.
        builder.Entity<DocumentSigningRequest>(b =>
        {
            b.ToTable("document_signing_requests", "platform");
            b.HasKey(r => r.Id);
            b.Property(r => r.Id)
             .HasConversion(id => id.Value, raw => new DocumentSigningRequestId(raw))
             .HasColumnName("id");
            b.Property(r => r.SubscriptionId)
             .HasConversion(id => id.Value, raw => new SubscriptionId(raw))
             .HasColumnName("subscription_id");
            // Same discriminated subject as Subscription/BillingPaymentMethod — a Kind + an opaque Guid,
            // not an FK (DEC-125).
            b.ComplexProperty(r => r.Subject, sb =>
            {
                sb.Property(x => x.Kind).HasColumnName("subject_kind");
                sb.Property(x => x.Id).HasColumnName("subject_id");
            });
            // Kind is a STRING (DocumentKind's own doc: not append-only-constrained), like
            // AcceptedLegalDocumentKind above.
            b.Property(r => r.Kind).HasColumnName("kind").HasConversion<string>().HasMaxLength(50);
            b.Property(r => r.DocumentVersion).HasColumnName("document_version");
            // A nullable-typed property backed by a non-nullable converter — the same shape
            // Subscription.PaymentMethodId uses above; EF composes the null handling itself.
            b.Property(r => r.InvoiceId)
             .HasColumnName("invoice_id")
             .HasConversion(new ValueConverter<SubscriptionInvoiceId, Guid>(id => id.Value, raw => new SubscriptionInvoiceId(raw)));
            b.ComplexProperty(r => r.Signer, gb =>
            {
                gb.Property(x => x.FullName).HasColumnName("signer_full_name").HasMaxLength(300);
                // A STRING like SignatureProvider below — SignerRole is a small, human-facing set with no
                // ordering meaning worth preserving positionally.
                gb.Property(x => x.Role).HasColumnName("signer_role").HasConversion<string>().HasMaxLength(50);
                gb.Property(x => x.TaxIdentifier).HasColumnName("signer_tax_identifier").HasMaxLength(20);
            });
            // Ordinal, append-only (SigningStatus has no persisted-string remark, unlike the enums above).
            b.Property(r => r.Status).HasColumnName("status");
            // A STRING, per SignatureProvider's own doc comment: closed to two members today, but BankID
            // has been flagged as a possible future IDENTIFICATION addition, and string persistence
            // sidesteps the append-only-ordinal constraint entirely rather than betting on member order.
            b.Property(r => r.Provider).HasColumnName("provider").HasConversion<string>().HasMaxLength(50);
            // Nullable complex property (SignatureProof?, inferred from the CLR type like Discount/
            // DeliveryLink above): absent until a signature is actually verified (#5356).
            b.ComplexProperty(r => r.Proof, pb =>
            {
                pb.Property(x => x.Provider).HasColumnName("proof_provider").HasConversion<string>().HasMaxLength(50);
                pb.Property(x => x.CertificateSubject).HasColumnName("proof_certificate_subject").HasMaxLength(1000);
                pb.Property(x => x.ArtifactStorageRef).HasColumnName("proof_artifact_storage_ref").HasMaxLength(300);
                pb.Property(x => x.SignedAt).HasColumnName("proof_signed_at");
                pb.Property(x => x.VerifiedAt).HasColumnName("proof_verified_at");
            });
            b.Property(r => r.FailureReason).HasColumnName("failure_reason").HasMaxLength(1000);
            b.Property(r => r.AttemptCount).HasColumnName("attempt_count");
            // Pinned at Request() time, immutable afterward (#6037) — the exact 64-char lowercase hex
            // ISignatureVerificationService (#6034) checks the uploaded artefact's signed content against.
            b.Property(r => r.DocumentSha256).HasColumnName("document_sha256").HasMaxLength(64).IsRequired();
            b.Property(r => r.RequestedAt).HasColumnName("requested_at");
            b.Property(r => r.ExpiresAt).HasColumnName("expires_at");
            b.Property(r => r.FinalizedAt).HasColumnName("finalized_at");
            b.Ignore(r => r.DomainEvents);

            b.HasIndex(r => r.SubscriptionId).HasDatabaseName("ix_document_signing_requests_subscription_id");
        });

        // #3180d — the webhook-reconciliation idempotency ledger. Infrastructure bookkeeping (like
        // admin_audit_logs), NOT a domain aggregate. The UNIQUE (order_id, status) index is the hard
        // backstop: a replayed callback that races past the application's IsProcessed check fails its
        // insert, rolling the whole reconcile transaction back rather than applying a second transition.
        builder.Entity<ProcessedBillingCallback>(b =>
        {
            b.ToTable("processed_billing_callbacks", "platform");
            b.HasKey(c => c.Id);
            b.Property(c => c.Id).HasColumnName("id");
            b.Property(c => c.OrderId).HasColumnName("order_id").HasMaxLength(200);
            b.Property(c => c.Status).HasColumnName("status").HasMaxLength(50);
            b.Property(c => c.ProcessedAt).HasColumnName("processed_at");
            b.HasIndex(c => new { c.OrderId, c.Status })
             .IsUnique()
             .HasDatabaseName("uq_processed_billing_callbacks_order_status");
        });
    }

    // #5499 — a row whose network name is no longer known, or whose URL no longer parses, is DROPPED
    // rather than failing the whole tenant read, same posture PractitionerProfileConfiguration's own
    // DeserializeSocialLinks takes: this is decorative, unverified, self-declared data, and one bad link
    // must not make the studio's whole settings/front door unloadable.
    private static IReadOnlyCollection<SocialLink> DeserializeSocialLinks(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json == "null" || json == "{}")
            return [];

        var raw = JsonSerializer.Deserialize<SocialLinkJson[]>(json)!;
        var result = new List<SocialLink>(raw.Length);
        foreach (var l in raw)
        {
            if (Enum.TryParse<SocialNetwork>(l.Network, out var network)
                && SocialLink.TryCreate(network, l.Url, out var link))
            {
                result.Add(link);
            }
        }

        result.Sort((a, b) => a.Network.CompareTo(b.Network));
        return result;
    }

    private sealed class SocialLinkJson
    {
        public string Network { get; set; } = null!;
        public string Url { get; set; } = null!;
    }

    // ShelterOnAlarm is the pre-DEC-359 free-text field: read-only legacy, never written. A row that has
    // it and no ShelterNote reads it as the note, cut to the note limit — reading never throws.
    private sealed record StoredAmenity(
        string Key, int? Hours, int? Floor, string? Choice, string? ShelterWhere, int? ShelterMinutes,
        string? ShelterOnAlarm, string? ShelterOutcome = null, string? ShelterNote = null,
        int? ShelterTransferMinutes = null)
    {
        public static StoredAmenity FromDomain(PlaceAmenity a) =>
            new(a.Key, a.Hours, a.Floor, a.Choice, a.ShelterWhere, a.ShelterMinutes, null,
                a.ShelterOutcome?.ToString(), a.ShelterNote, a.ShelterTransferAfterMinutes);

        public static PlaceAmenity ToDomain(StoredAmenity a)
        {
            // The three names #7743 stored before D16-S4 renamed the values: a row written then still reads as
            // its rule instead of as «no rule». `ContinueInShelter` («the class continues IN the shelter», the
            // studio moves) has no exact successor: `ContinueOnSite` would publish «the class is not interrupted,
            // we stay put» — a claim the studio never made, during an alarm. It maps to the protective reading,
            // `PauseAndShelter` (go to the shelter, continue after the all-clear). QA review of #7769.
            var outcome = a.ShelterOutcome switch
            {
                "ContinueInShelter" => ShelterAlarmOutcome.PauseAndShelter,
                "PauseUntilAllClear" => ShelterAlarmOutcome.PauseAndShelter,
                "Cancelled" => ShelterAlarmOutcome.Cancel,
                _ => Enum.TryParse<ShelterAlarmOutcome>(a.ShelterOutcome, ignoreCase: false, out var parsed)
                    && Enum.IsDefined(parsed) ? parsed : (ShelterAlarmOutcome?)null,
            };
            // A row written before D16-S4 has no threshold; the rule that pauses the class carries the default
            // (Build gives it to every new row), so a consumer never has to read null as 45 itself.
            var transfer = a.ShelterTransferMinutes
                ?? (outcome == ShelterAlarmOutcome.PauseAndShelter ? PlaceAmenity.DefaultTransferAfterMinutes : null);
            var note = a.ShelterNote ?? a.ShelterOnAlarm;
            if (note is { Length: > PlaceAmenity.MaxNoteLength })
                note = note[..PlaceAmenity.MaxNoteLength];
            return PlaceAmenity.Rehydrate(
                a.Key, a.Hours, a.Floor, a.Choice, a.ShelterWhere, a.ShelterMinutes, outcome, note,
                transfer);
        }
    }

    private sealed record StoredOwnAmenity(string Text, string? Group);

    private sealed record StoredNearby(string Kind, int? Metres, string? Place)
    {
        public static StoredNearby FromDomain(PlaceNearby n) => new(n.Kind.ToString(), n.Metres, n.Place?.ToString());

        // A kind or a place word this build does not know (a value a later release wrote) drops the whole row rather than throwing: a read
        // never throws, and a row with neither a distance nor a place would be one the domain forbids.
        public static PlaceNearby? ToDomain(StoredNearby n)
        {
            if (!Enum.TryParse<PlaceNearbyKind>(n.Kind, false, out var kind) || !Enum.IsDefined(kind))
                return null;
            if (n.Place is null)
                return PlaceNearby.Rehydrate(kind, n.Metres, null);

            return Enum.TryParse<PlaceNearbyPlace>(n.Place, false, out var word) && Enum.IsDefined(word)
                ? PlaceNearby.Rehydrate(kind, n.Metres, word)
                : null;
        }
    }
}
