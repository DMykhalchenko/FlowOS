// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Platform.Domain.Tenants;

public sealed class Tenant : IHasDomainEvents
{
    private readonly List<object> _events = [];
    private readonly List<SocialLink> _socialLinks = [];
    private readonly List<MediaRef> _gallery = [];

    // #5501 — same bound as PractitionerProfile.MaxGalleryItems; no product reason for the two to differ.
    private const int MaxGalleryItems = 12;

    // #5507 — owner ruling (Telegram, 2026-09-09): a studio that never opens Studio Settings should
    // already be in the zone its users are in, not UTC. Deliberately NOT retroactive: an existing tenant
    // already sitting on the old "UTC" default is indistinguishable from one that chose UTC, so this
    // only changes what a newly created `Tenant` starts at (see `Create` below) — no migration rewrites
    // stored rows.
    public const string DefaultTimeZoneId = "Europe/Kyiv";

    // #5979 — the floor for the reason an operator gives to suspend or deactivate a studio. The reason is what
    // the operator audit trail and the studio's status history show, so a one-word answer defeats both. It is
    // the same number #5975 set for the operator repair actions: one floor on the operator surface, not one
    // per page. Kept in the aggregate (not a client check) so the legacy /admin/tenants/* endpoints inherit it.
    // Checked only when a change WILL be made: a repeat is still the silent no-op it always was, and a
    // deactivated studio still answers tenant.already_deactivated, not a demand to lengthen a reason that
    // could never have succeeded.
    public const int MinReasonLength = 10;

    // #8020 / DEC-229 — the ceiling for the studio name, wired to the `name` column
    // (HasMaxLength(Tenant.MaxNameLength)). Both Create and Rename check it, so a name over the bound
    // gets a typed error here instead of a provider exception at SaveChanges, on either path.
    public const int MaxNameLength = 200;

    public TenantId Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Slug { get; private set; } = string.Empty;
    public TenantStatus Status { get; private set; } = TenantStatus.Active;

    // DEC-296 K-T2 — what the owner sees as the cause while Suspended; NotSpecified otherwise and whenever
    // the cause is not known. Never derived from the operator's free-text reason.
    public SuspensionDisplayReason SuspensionDisplayReason { get; private set; } = SuspensionDisplayReason.NotSpecified;
    public string TimeZoneId { get; private set; } = DefaultTimeZoneId;
    public string? StreetAddress { get; private set; }
    public string? AddressLocality { get; private set; }

    // D52-P8 (#7444): the clarification that follows the street on every public line that names the space's address — floor, yard, entrance
    // («вул. Сагайдачного, 12 · 2 поверх»). Optional; blank is none; at most MaxAddressNoteLength characters.
    public const int MaxAddressNoteLength = 60;

    public string? AddressNote { get; private set; }

    // #10213 (baseline Q7): the neighbourhood the space's owner picked from the city's fixed list — a slug of config/catalogues/cities.json,
    // stored as a key and not a name so a renamed district does not orphan it. The domain checks only the shape; that the key is on
    // the list of the space's own city is the application's check (the list is configuration, not a domain type). Null is none.
    public const int MaxAddressDistrictLength = 40;

    public string? AddressDistrict { get; private set; }
    public GeoCoordinates? Coordinates { get; private set; }
    public string? Telephone { get; private set; }
    public string? GoogleBusinessProfileUrl { get; private set; }
    public bool IsGoogleSignInEnabled { get; private set; } = true;
    public bool IsFacebookSignInEnabled { get; private set; } = true;

    // #4296 — where the studio's platform-subscription fiscal receipt is sent (LiqPay rro_info
    // delivery_emails). Deliberately separate from Telephone/GoogleBusinessProfileUrl in
    // UpdateStudioSettings: this is a billing concern, not a storefront-facing detail, and null is a
    // legitimate, common state — a studio that has never set one simply gets no emailed receipt yet
    // (InitiateSubscriptionChargeHandler sends rro_info with empty delivery_emails, not no rro_info).
    public Email? BillingContactEmail { get; private set; }

    // #4086 — the studio's own brand mark: an opaque media REF, not a URL, matching this module's own
    // sibling (`FlowOSUser.AvatarRef`) and ADR-0011's addressing model, where a key is explicitly "not a
    // filesystem path, not a URL". The Web layer composes `/media/{ref}` at the render boundary, as it
    // already does for every avatar. Storing the URL instead — the shape `Hall.PhotoUrl` uses — would let
    // an off-site origin into the field, and CSP is `img-src 'self' data:`: the browser would refuse it
    // and the studio would watch its logo silently vanish. A bare key cannot name another origin at all,
    // so the bad state is unrepresentable rather than merely rejected.
    //
    // Null for every tenant that has not set one, permanently — a studio without a logo renders the
    // generated initial disc, which is a complete state and not a migration left half-finished. This is
    // NOT the platform favicon or the FlowOS wordmark; those stay FlowOS's own, served from wwwroot for
    // every tenant alike.
    public string? LogoRef { get; private set; }

    // #5447 — what this studio is, in the studio's own words, for its public front door. Null is the
    // ordinary state and renders no region at all; see `docs/ui/pages/s/[Slug]/spec.md` → Про студію
    // for why this is a stored field rather than an excerpt of a content page.
    public StudioAbout? About { get; private set; }

    // #3745 — the booking-acceptance gate. Null (default, every existing tenant) = booking has always been
    // open; a value in the future = the public storefront shows the schedule but refuses every booking path
    // (server-side, not merely a hidden button) until this moment passes. A date rather than a bool: the
    // studio-facing string that announces the date and the check that enforces it read the SAME field, so
    // moving the date is a one-value edit that keeps the announcement and the behaviour in sync.
    public DateTimeOffset? BookingOpensAtUtc { get; private set; }

    // #5621 — owner ruling (Telegram, 2026-09-14): one value per studio, no per-class-type or per-slot
    // override. Applies to bookings already made, not only new ones — Booking.Cancel computes its
    // deadline from the slot's own start time at the moment of cancellation (#3082), so there is no
    // stored policy snapshot for a changed setting to leave stale. Default 4h — a DELIBERATE behaviour
    // change from the 24h every one of the four call sites previously hardcoded, not a preserved default.
    public int CancellationWindowHours { get; private set; } = DefaultCancellationWindowHours;

    // #6957 / DEC-165 — the format and room link this studio's create form opens with. A pre-fill, never a
    // rule: a slot copies the values at creation and later edits here never touch it. The link is stored as
    // the validated string; it never travels (no event, no DTO of a public surface).
    public ClassFormat? DefaultClassFormat { get; private set; }

    public string? DefaultMeetingLink { get; private set; }

    // D52-B1 / #10300 — the «cancel if too few bookings» rule this space's create form opens with: both values or neither
    // (null = the switch starts off). A pre-fill, never a rule: a class copies it at creation and later edits here never
    // touch it. Platform holds no Scheduling types, so the hours list is restated here and a test pins it to
    // Scheduling's MinBookingsRule.AllowedHours.
    public int? DefaultMinBookings { get; private set; }

    public int? DefaultMinBookingsHoursBefore { get; private set; }

    // #13155 (D52-X104) — «Нагадати»: the minimum a new class opens with when the space's rule is the reminder. A space's default is one of nothing, this, or the cancel pair above —
    // never two. A pre-fill, like the pair: a class copies it at creation.
    public int? DefaultRemindBelow { get; private set; }

    public static readonly IReadOnlyList<int> MinBookingsAllowedHours = [1, 2, 3, 6, 12, 24];

    public const int DefaultCancellationWindowHours = 4;

    // D52-X90 / #7677 — how many hours before a class that is below its own minimum this space's people are warned («мало записаних»). One value per space; a
    // space that never chose has the default, so nothing changes for it. Its screen is a later layer.
    public int LowAttendanceWarningHours { get; private set; } = DefaultLowAttendanceWarningHours;

    public const int DefaultLowAttendanceWarningHours = 6;

    public static readonly IReadOnlyList<int> LowAttendanceWarningAllowedHours = [3, 6, 12, 24];

    // DEC-229 item 1 / D16-M1, D16-M2 — what this space is and how it is used. Both have a default rather
    // than a null, so every tenant created before this existed reads as a hoteling studio (Rental) without
    // a backfill that would have to guess; the migration's column defaults carry the same two values.
    public PremisesKind PremisesKind { get; private set; } = PremisesKind.Studio;

    public OperatingMode OperatingMode { get; private set; } = OperatingMode.Rental;

    // #5499 — the studio's own accounts elsewhere, rendered on `/s/{slug}`. Same shared value object and
    // canon render order as `PractitionerProfile.SocialLinks` (#5514) — a studio's front door and a
    // practitioner's speak the same language for this region. Held in `SocialNetwork`'s own declaration
    // order rather than insertion order, so the public page and the editor iterate one order neither of
    // them has to define. At most one link per network is structural — SetSocialLink replaces.
    public IReadOnlyCollection<SocialLink> SocialLinks => _socialLinks.AsReadOnly();

    // #5501 — the studio's own curated front-door photos, mirroring PractitionerProfile.Gallery: a
    // one-hall studio was structurally capped at ONE gallery image because the region composed only
    // `Hall.PhotoUrl` (docs/ui/pages/s/[Slug]/spec.md → Gallery). This is additive, not a replacement —
    // the front door still composes hall photos alongside these — so a studio that photographed its
    // rooms loses nothing; it gains a curation the room count no longer bounds.
    public IReadOnlyCollection<MediaRef> Gallery => _gallery.AsReadOnly();

    // D52-G1, DEC-424 — where the cover (the FIRST photo) is cropped around, for both of its shapes. Two columns, a point and not a rectangle; the centre until the owner touches the photo.
    public double CoverFocusX { get; private set; } = 0.5;

    public double CoverFocusY { get; private set; } = 0.5;

    public CoverFocus CoverFocus => CoverFocus.From(CoverFocusX, CoverFocusY);

    // D52-P7(3), DEC-177: the gallery is an ORDERED list and its FIRST photo is the cover — the hero of the front door. There is no second designation:
    // the former DefaultGalleryItem was another source of the same truth and is gone (its photo was moved to the front by the migration).
    // Dragging a photo to the first place is how a photo becomes the cover.

    // #7439, DEC-259 — the colour of the space's «Записатися» key (a ready colour or a custom one, never under AA). Null is «not chosen»: every reader falls back to
    // `TenantAccent.Default`, so a tenant created before this existed needs no backfill.
    public TenantAccent? Accent { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();


    public void ClearDomainEvents() => _events.Clear();

    private Tenant() { }

    private Tenant(TenantId id, string name, string slug)
    {
        Id = id;
        Name = name;
        Slug = slug;
    }

    public static Tenant Create(TenantId id, string name, string slug)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("tenant.name_required");

        if (string.IsNullOrWhiteSpace(slug))
            throw new InvalidOperationException("tenant.slug_required");

        var trimmedName = name.Trim();
        if (trimmedName.Length > MaxNameLength)
            throw new InvalidOperationException("tenant.name_too_long");

        return new Tenant(id, trimmedName, slug.Trim().ToLowerInvariant());
    }

    // #3898 — the slug is the studio's public address (`/s/{slug}`, `/pages/{slug}/…`), so changing it
    // breaks every link already printed outside the app. There is no self-service rename behind this: it
    // exists for a correction the platform owns — the reference studio was seeded as `sintez`, a
    // transliteration of a name written `Syntez` everywhere else — and the old address is answered by
    // `PublicSurfaceExistenceMiddleware`'s renamed-slug redirect, not left to 404. Uniqueness is the
    // `ix_tenants_slug` index's to enforce, as it is for `Create`.
    public void ChangeSlug(string slug)
    {
        if (string.IsNullOrWhiteSpace(slug))
            throw new InvalidOperationException("tenant.slug_required");

        Slug = slug.Trim().ToLowerInvariant();
    }

    // #8020 / DEC-229 — the studio changes its display name from the edit surface. Unlike ChangeSlug this
    // has no public-address consequence: the name is not an address, so no link breaks and nothing has to
    // redirect. The premises wizard does NOT call this — it names the space at Create (venues/spec.md:148).
    // No domain event: nothing downstream consumes "a studio renamed", matching ChangeSlug and the other
    // storefront setters on this aggregate.
    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("tenant.name_required");

        var trimmed = name.Trim();
        if (trimmed.Length > MaxNameLength)
            throw new InvalidOperationException("tenant.name_too_long");

        Name = trimmed;
    }

    public void Suspend(string actor, string reason, DateTimeOffset now, SuspensionDisplayReason displayReason = SuspensionDisplayReason.NotSpecified)
    {
        if (Status == TenantStatus.Suspended)
            return;
        if (Status == TenantStatus.Deactivated)
            throw new InvalidOperationException("tenant.already_deactivated");

        RequireReason(reason);
        if (!Enum.IsDefined(displayReason))
            throw new InvalidOperationException("tenant.display_reason_invalid");

        Status = TenantStatus.Suspended;
        SuspensionDisplayReason = displayReason;
        _events.Add(new TenantSuspended(Id, actor, reason, now));
    }

    public void Activate(string actor, DateTimeOffset now)
    {
        if (Status == TenantStatus.Active)
            return;
        if (Status == TenantStatus.Deactivated)
            throw new InvalidOperationException("tenant.already_deactivated");

        Status = TenantStatus.Active;
        SuspensionDisplayReason = SuspensionDisplayReason.NotSpecified;
        _events.Add(new TenantActivated(Id, actor, now));
    }

    public void Deactivate(string actor, string reason, DateTimeOffset now)
    {
        if (Status == TenantStatus.Deactivated)
            return;

        RequireReason(reason);
        Status = TenantStatus.Deactivated;
        SuspensionDisplayReason = SuspensionDisplayReason.NotSpecified;
        _events.Add(new TenantDeactivated(Id, actor, reason, now));
    }

    private static void RequireReason(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < MinReasonLength)
            throw new InvalidOperationException("tenant.reason_required");
    }

    public void UpdateStudioSettings(
        string actor,
        string? streetAddress,
        string? addressLocality,
        string? telephone,
        string? googleBusinessProfileUrl,
        string timeZoneId,
        GeoCoordinates? coordinates,
        DateTimeOffset now)
    {
        if (googleBusinessProfileUrl is not null && !IsValidGbpUrl(googleBusinessProfileUrl))
            throw new InvalidOperationException("tenant.invalid_gbp_url");

        if (string.IsNullOrWhiteSpace(timeZoneId) || !TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out _))
            throw new InvalidOperationException("tenant.invalid_timezone");

        string? normalizedTelephone = null;
        if (!string.IsNullOrWhiteSpace(telephone))
        {
            if (!PhoneNumber.TryCreate(telephone, out var parsedPhone))
                throw new InvalidOperationException("tenant.invalid_telephone");
            normalizedTelephone = parsedPhone.Value;
        }

        var normalizedStreetAddress = NullIfBlank(streetAddress);

        // Pairing and range are GeoCoordinates' business (INV-TEN-004) — by the time a value reaches
        // here it cannot be half a pair or out of range. What the value object cannot know is the rest
        // of this aggregate: a coordinate pair with no address text describes a pin nobody can read
        // or correct (INV-TEN-005).
        if (coordinates.HasValue && normalizedStreetAddress is null)
            throw new InvalidOperationException("tenant.coordinates_require_address");

        StreetAddress = normalizedStreetAddress;
        AddressLocality = NullIfBlank(addressLocality);
        Coordinates = coordinates;
        Telephone = normalizedTelephone;
        GoogleBusinessProfileUrl = NullIfBlank(googleBusinessProfileUrl);
        TimeZoneId = timeZoneId;

        _events.Add(new StudioSettingsUpdated(Id, actor, now));
    }

    // D52-P8 (owner 09.11 20:00): the address is ONE value — street, city, the clarification after the street and the pin move together,
    // in one commit, so there is never a state with a new street over an old clarification. Its own method, not parameters of UpdateStudioSettings:
    // that one is called from a dozen places that would otherwise wipe a stored note by omitting it (the reason Coordinates is required there).
    // The note is plain text: blank clears it and nothing else is checked but the length.
    public void ChangeAddress(
        string actor,
        string? streetAddress,
        string? addressLocality,
        string? addressNote,
        GeoCoordinates? coordinates,
        DateTimeOffset now)
    {
        var normalizedStreet = NullIfBlank(streetAddress);
        var normalizedNote = NullIfBlank(addressNote);

        if (normalizedNote is not null && normalizedNote.Length > MaxAddressNoteLength)
            throw new InvalidOperationException("tenant.address_note_too_long");

        // INV-TEN-005, the same as UpdateStudioSettings: a pin with no address text is a pin nobody can read or correct.
        if (coordinates.HasValue && normalizedStreet is null)
            throw new InvalidOperationException("tenant.coordinates_require_address");

        StreetAddress = normalizedStreet;
        AddressLocality = NullIfBlank(addressLocality);
        AddressNote = normalizedNote;
        Coordinates = coordinates;

        _events.Add(new StudioSettingsUpdated(Id, actor, now));
    }

    public void ChangeDistrict(string actor, string? districtSlug, DateTimeOffset now)
    {
        var normalized = NullIfBlank(districtSlug);
        if (normalized is not null && (normalized.Length > MaxAddressDistrictLength || !IsDistrictSlug(normalized)))
            throw new InvalidOperationException("tenant.invalid_district");

        AddressDistrict = normalized;
        _events.Add(new StudioSettingsUpdated(Id, actor, now));
    }

    private static bool IsDistrictSlug(string value) =>
        value.All(ch => ch is >= 'a' and <= 'z' or '-') && !value.StartsWith('-') && !value.EndsWith('-') && !value.Contains("--", StringComparison.Ordinal);

    // Blank clears it (same convention as ChangeSlug's siblings that accept optional text): a studio
    // that stops using a billing contact goes back to "no emailed receipt yet", not an invalid state.
    public void SetBillingContactEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            BillingContactEmail = null;
            return;
        }

        if (!Email.TryCreate(email, out var parsed))
            throw new InvalidOperationException("tenant.invalid_billing_contact_email");

        BillingContactEmail = parsed;
    }

    // Blank clears it, the same convention SetBillingContactEmail above follows: a studio that deletes
    // what it wrote goes back to having written nothing, which is a legitimate state the page renders
    // by rendering no region — not an invalid one.
    public void SetAbout(string? about)
    {
        About = string.IsNullOrWhiteSpace(about) ? null : new StudioAbout(about);
    }

    public void ClearAbout() => About = null;

    // Blank clears it (back to the default colour). A colour that is not one, or that the text of the key cannot be read on (AA, 4.5 : 1), is refused with its own key —
    // the same refusal the screen shows before it is asked. No domain event, the posture SetAbout takes: the readers ask for the colour, nothing is told it changed.
    public void SetAccent(string? hex)
    {
        Accent = string.IsNullOrWhiteSpace(hex) ? null : TenantAccent.Parse(hex);
    }

    // #5499 — no domain event, the same posture SetAbout/SetBillingContactEmail/SetLogo already take on
    // this aggregate: nothing downstream consumes "a studio's link changed", so nothing is raised for it.
    public void SetSocialLink(SocialLink link)
    {
        _socialLinks.RemoveAll(l => l.Network == link.Network);
        _socialLinks.Add(link);
        _socialLinks.Sort((a, b) => a.Network.CompareTo(b.Network));
    }

    // Paired with the setter like every other optional field here (About, BillingContactEmail). Clearing a
    // network the studio never set is a no-op rather than a refusal: the settings tab saves each row as it
    // is left, and most rows are legitimately empty.
    public void ClearSocialLink(SocialNetwork network) => _socialLinks.RemoveAll(l => l.Network == network);

    public void SetGoogleSignInEnabled(bool enabled)
    {
        IsGoogleSignInEnabled = enabled;
    }

    public void SetFacebookSignInEnabled(bool enabled)
    {
        IsFacebookSignInEnabled = enabled;
    }

    // A verb of its own rather than a parameter on UpdateStudioSettings, because the settings surface
    // saves per row (page-canon §5a): a logo commits on the upload that produced it, not on the change
    // that leaves a text field. Same empty-ref rule and same separate clearing verb as
    // `FlowOSUser.SetAvatar`/`ClearAvatar` — an empty ref is not a mark, and storing one renders a broken
    // <img> at every place the studio is shown.
    public void SetLogo(string logoRef)
    {
        if (string.IsNullOrWhiteSpace(logoRef))
            throw new InvalidOperationException("tenant.logo_ref_required");

        LogoRef = logoRef;
    }

    // Removing a logo returns the studio to the generated initial disc — a state the public pages
    // already render for every tenant that never had one. It is not an error and needs no confirmation.
    public void ClearLogo() => LogoRef = null;

    public void SetBookingOpensAt(DateTimeOffset? bookingOpensAtUtc)
    {
        BookingOpensAtUtc = bookingOpensAtUtc;
    }

    public void SetLowAttendanceWarningHours(int hours)
    {
        if (!LowAttendanceWarningAllowedHours.Contains(hours))
            throw new InvalidOperationException("tenant.invalid_low_attendance_hours");

        LowAttendanceWarningHours = hours;
    }

    public void SetCancellationWindowHours(int hours)
    {
        if (hours < 0)
            throw new InvalidOperationException("tenant.invalid_cancellation_window");

        CancellationWindowHours = hours;
    }

    // The kind is descriptive and the mode is not, so both are checked as defined values: an undefined number
    // from a stale client would otherwise be stored and read back as no mode at all.
    public void SetPremisesProfile(PremisesKind kind, OperatingMode mode)
    {
        if (!Enum.IsDefined(kind))
            throw new InvalidOperationException("tenant.premises_kind_invalid");

        if (!Enum.IsDefined(mode))
            throw new InvalidOperationException("tenant.operating_mode_invalid");

        PremisesKind = kind;
        OperatingMode = mode;
    }

    public void SetDefaultClassFormat(ClassFormat? format) => DefaultClassFormat = format;

    public void SetDefaultMinBookingsRule(int? minBookings, int? hoursBefore, int? remindBelow = null)
    {
        if (remindBelow is { } remind)
        {
            if (minBookings is not null || hoursBefore is not null || remind < 1)
                throw new InvalidOperationException("schedule.min_bookings_invalid");

            DefaultMinBookings = null;
            DefaultMinBookingsHoursBefore = null;
            DefaultRemindBelow = remind;
            return;
        }

        DefaultRemindBelow = null;
        if (minBookings is null && hoursBefore is null)
        {
            DefaultMinBookings = null;
            DefaultMinBookingsHoursBefore = null;
            return;
        }

        if (minBookings is not { } count || hoursBefore is not { } hours)
            throw new InvalidOperationException("schedule.min_bookings_invalid");
        if (count < 1)
            throw new InvalidOperationException("schedule.min_bookings_invalid");
        if (!MinBookingsAllowedHours.Contains(hours))
            throw new InvalidOperationException("schedule.min_bookings_hours_invalid");

        DefaultMinBookings = count;
        DefaultMinBookingsHoursBefore = hours;
    }

    // A blank value clears the default; anything else must be a valid MeetingLink (DEC-163 item 2).
    public void SetDefaultMeetingLink(string? link) =>
        DefaultMeetingLink = string.IsNullOrWhiteSpace(link) ? null : MeetingLink.Create(link).Value;

    // #5501 — same invariants as PractitionerProfile.AddGalleryItem: no product reason for a studio's
    // own curated gallery to behave differently from a practitioner's.
    public void AddGalleryItem(MediaRef item)
    {
        if (item.IsEmpty)
            throw new InvalidOperationException("tenant.gallery_item_invalid");

        if (_gallery.Count >= MaxGalleryItems)
            throw new InvalidOperationException("tenant.gallery_full");

        if (_gallery.Any(g => g.Key == item.Key))
            throw new InvalidOperationException("tenant.gallery_item_exists");

        _gallery.Add(item);
    }

    public void RemoveGalleryItem(MediaRef item)
    {
        var existing = _gallery.FirstOrDefault(g => g.Key == item.Key);
        if (existing.IsEmpty)
            throw new InvalidOperationException("tenant.gallery_item_not_found");

        var cover = CoverKey();
        _gallery.Remove(existing);
        ResetFocusWhenCoverChanged(cover);
    }

    // The same rule as PractitionerProfile.ReorderGallery: the new order is a permutation of the stored photos — nothing added, nothing dropped,
    // nothing twice. The first element is the cover.
    public void ReorderGallery(IReadOnlyList<MediaRef> order)
    {
        if (order.Count != _gallery.Count
            || order.Select(o => o.Key).Distinct(StringComparer.Ordinal).Count() != order.Count
            || order.Any(o => _gallery.All(g => g.Key != o.Key)))
            throw new InvalidOperationException("tenant.gallery_order_invalid");

        var cover = CoverKey();
        var byKey = _gallery.ToDictionary(g => g.Key, StringComparer.Ordinal);
        _gallery.Clear();
        _gallery.AddRange(order.Select(o => byKey[o.Key]));
        ResetFocusWhenCoverChanged(cover);
    }

    /// <summary>The cover's point of interest. A photo that is not the cover has none, so a gallery with no photo refuses it.</summary>
    public void SetCoverFocus(CoverFocus focus)
    {
        if (_gallery.Count == 0)
            throw new InvalidOperationException("tenant.cover_focus_no_cover");

        CoverFocusX = focus.X;
        CoverFocusY = focus.Y;
    }

    private string? CoverKey() => _gallery.Count == 0 ? null : _gallery[0].Key;

    // A point belongs to a photo: when another photo becomes the cover (a removal, a reorder) the new one starts at the centre (D52-X34).
    private void ResetFocusWhenCoverChanged(string? coverBefore)
    {
        if (!string.Equals(coverBefore, CoverKey(), StringComparison.Ordinal))
        {
            CoverFocusX = 0.5;
            CoverFocusY = 0.5;
        }
    }

    // The single check every booking path (public storefront, direct URL, HTTP API, Telegram, waitlist)
    // must call before it lets a visitor take an action — never re-derive this from BookingOpensAtUtc at
    // the call site, or a caller that forgets ">= " vs "> " silently disagrees with this one.
    public bool IsBookingOpen(DateTimeOffset nowUtc) => BookingOpensAtUtc is null || nowUtc >= BookingOpensAtUtc;

    private static bool IsValidGbpUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return false;
        return uri.Host.Equals("maps.google.com", StringComparison.OrdinalIgnoreCase)
            || uri.Host.Equals("maps.app.goo.gl", StringComparison.OrdinalIgnoreCase);
    }

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
