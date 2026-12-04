// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Practitioner.Domain.Aggregates;

public sealed class PractitionerProfile : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];
    private readonly List<PractitionerDiscipline> _disciplines = [];
    private readonly List<MediaRef> _gallery = [];
    private readonly List<SocialLink> _socialLinks = [];
    private readonly List<string> _audiences = [];

    private const int MaxGalleryItems = 12;

    public PractitionerProfileId Id { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    public string DisplayName { get; private set; } = null!;
    public PractitionerSlug Slug { get; private set; }
    public PractitionerStatus Status { get; private set; }

    // #9974 — the ONE predicate for «a public surface may link to this profile or list it»: the profile is Active AND its address is not shaped like a phone number (#6937 refuses such a slug for
    // a new profile, but rows written before that rule exist). A catalogue card, a studio's teacher row, an event's leader link and a sitemap entry all ask this, so no surface can keep a rule of its own.
    // The direct /p page still answers; it carries noindex until the slug is changed.
    public bool IsLinkable => Status == PractitionerStatus.Active && !PractitionerSlug.LooksLikePhone(Slug.Value);

    // NO AVATAR HERE. A face belongs to the PERSON (#2681, owner ruling 2026-07-14: «залишаємо одне
    // обличчя»), and it now lives on `FlowOSUser.AvatarRef` alone.
    //
    // It hung here, off the ROLE, and the image never did: the upload always wrote it under
    // `MediaScope.ForPlatform(actorId)` — keyed to the human. Only the pointer was filed under a role, and
    // that one misplaced pointer meant a student could not have a face at all (#2666), while a teacher
    // quietly grew TWO — /me/profile wrote the person's, /practitioner/profile wrote the role's, neither
    // screen knew the other existed, and a teacher who changed their photo in one place found the old one
    // still looking back from the other.
    //
    // A role is a FACET of a human (ADR-0016, #2583), not an entity beside them. A facet has no face of
    // its own — so this field is gone rather than kept "just in case", and the divergence between sibling
    // aggregates is closed instead of documented.

    // Optional self-declared practice city, surfaced on the unified Profile hero (#1753).
    public Location? Location { get; private set; }

    // Optional self-declared "about me and my practice" text, surfaced on the unified Profile hero (#2773).
    // Same shape as Location: a nullable value object, set/cleared through the aggregate, never persisted
    // as an empty string.
    public PractitionerBio? Bio { get; private set; }

    // Optional self-declared year the practitioner began practising — the OWNER-EDITABLE source for
    // "N років практики" on the Discover hero (#2818, Danylo 2026-07-21). It supersedes the CreatedAtUtc-
    // derived value BELOW for that surface: platform tenure understates a teacher who practised for years
    // before joining, and a reputation card may omit but must not understate. Absent → null.
    public PracticeSince? PracticeSince { get; private set; }

    // Owner ruling on #6311 (2026-09-26): a teacher who never set it gets 4 hours — the same default the
    // studio's own window carries (Tenant.DefaultCancellationWindowHours).
    public const int DefaultCancellationWindowHours = 4;

    public int CancellationWindowHours { get; private set; } = DefaultCancellationWindowHours;

    // #6957 / DEC-165 — the format and room link this teacher's create form opens with. A pre-fill, never a
    // rule: a slot copies the values at creation and later edits here never touch it. The link is stored as
    // the validated string; it never travels (no event, no DTO of a public surface).
    public ClassFormat? DefaultClassFormat { get; private set; }

    public string? DefaultMeetingLink { get; private set; }

    // When the profile was created on the platform. Was the source for a DERIVED practice-time; for the
    // Discover hero that is now the owner-declared PracticeSince ABOVE (#2818). Set once at creation.
    public DateTimeOffset CreatedAtUtc { get; private set; }

    public IReadOnlyCollection<PractitionerDiscipline> Disciplines => _disciplines.AsReadOnly();
    public IReadOnlyCollection<MediaRef> Gallery => _gallery.AsReadOnly();

    // D52-G1, DEC-424 — where the cover (the FIRST photo) is cropped around, for both of its shapes. Two columns, a point and not a rectangle; the centre until the owner touches the photo.
    public double CoverFocusX { get; private set; } = 0.5;

    public double CoverFocusY { get; private set; } = 0.5;

    public CoverFocus CoverFocus => CoverFocus.From(CoverFocusX, CoverFocusY);

    // #5514 — the practitioner's own accounts elsewhere, rendered as the last region of /p/{slug}. Held in
    // the canon render order (SocialNetwork's own declaration order) rather than insertion order, so the
    // public page and the editor iterate one order neither of them has to define. At most one link per
    // network is structural — SetSocialLink replaces — not an invariant something re-checks.
    public IReadOnlyCollection<SocialLink> SocialLinks => _socialLinks.AsReadOnly();

    // «Для кого» (D49-D6): catalogue keys of the audiences this teacher works with; separate from the disciplines.
    public IReadOnlyCollection<string> Audiences => _audiences.AsReadOnly();
    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private PractitionerProfile() { }

    private PractitionerProfile(PractitionerProfileId id, PlatformActorId actorId, string displayName, PractitionerSlug slug)
    {
        Id = id;
        ActorId = actorId;
        DisplayName = displayName;
        Slug = slug;
        Status = PractitionerStatus.Draft;
    }

    public static PractitionerProfile Create(PlatformActorId actorId, string displayName)
    {
        var name = NormalizeDisplayName(displayName);

        var id = PractitionerProfileId.New();
        var derived = PractitionerSlug.Derive(name);
        var slug = PractitionerSlug.LooksLikePhone(derived.Value) || PractitionerSlug.IsReserved(derived.Value) ? PractitionerSlug.Opaque(id) : derived;
        var profile = new PractitionerProfile(id, actorId, name, slug);
        profile.CreatedAtUtc = DateTimeOffset.UtcNow;
        profile.AddDomainEvent(new PractitionerProfileCreated(actorId, profile.Id, name, DateTimeOffset.UtcNow));

        return profile;
    }

    public void SetSlug(PractitionerSlug slug)
    {
        if (Status == PractitionerStatus.Deleted)
            throw new InvalidOperationException("practitioner.profile_deleted");

        Slug = slug;
    }

    // #3887 — the name a practitioner is known by was set once at Create and never editable again. Does
    // NOT touch Slug: the slug is a separate, deliberate identity (SetSlug, above) and a passing rename
    // must not silently break every bookmark/QR/link pointing at the old one.
    public void SetDisplayName(string displayName)
    {
        EnsureNotDeleted();
        DisplayName = NormalizeDisplayName(displayName);
        AddDomainEvent(new PractitionerDisplayNameSet(ActorId, Id, DisplayName, DateTimeOffset.UtcNow));
    }

    // #5217 — the aggregate is the only place every door passes through, so the column's bound is
    // enforced here rather than at each Web handler. Checked on the TRIMMED value, the one that gets
    // stored: a name that fits only because of its padding must not reach a varchar(200) insert, which
    // fails as a DbUpdateException — a 500 — instead of a refusal anyone can act on.
    private static string NormalizeDisplayName(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
            throw new InvalidOperationException("practitioner.display_name_required");

        var normalized = displayName.Trim();
        if (normalized.Length > ProfileDisplayName.MaxLength)
            throw new InvalidOperationException("practitioner.display_name_too_long");

        // #5737 — DisplayName is PUBLIC (the /practitioners directory row and the /p/{slug} hero both
        // render it verbatim to an anonymous visitor), so a value shaped like an email address must
        // never reach here: it is contact data, not a name, and every door that resolves one from an
        // account (a fallback to the account's own email, a person mistyping it into a "your name"
        // field) is a leak of the same shape. This refuses NEW writes only — a row written before this
        // guard existed needs a read-side repair instead (PublicDisplayName.Sanitize, #5806).
        if (PublicDisplayName.LooksLikeEmail(normalized))
            throw new InvalidOperationException("practitioner.display_name_looks_like_email");

        return normalized;
    }

    public void Activate()
    {
        if (Status != PractitionerStatus.Draft)
            throw new InvalidOperationException("practitioner.profile_not_in_draft");

        if (_disciplines.Count == 0)
            throw new InvalidOperationException("practitioner.at_least_one_discipline_required");

        Status = PractitionerStatus.Active;
        AddDomainEvent(new PractitionerProfileActivated(ActorId, Id, DateTimeOffset.UtcNow));
    }

    public void Suspend(string reasonCode, PlatformActorId? operatorId = null)
    {
        if (string.IsNullOrWhiteSpace(reasonCode))
            throw new InvalidOperationException("practitioner.reason_code_required");

        if (Status is not (PractitionerStatus.Draft or PractitionerStatus.Active))
            throw new InvalidOperationException("practitioner.profile_cannot_be_suspended");

        Status = PractitionerStatus.Suspended;
        AddDomainEvent(new PractitionerProfileSuspended(ActorId, Id, reasonCode, DateTimeOffset.UtcNow, operatorId));
    }

    // #12075 — Suspend had no way out but Delete. DEC-139 retired it from the operator flow (operator hiding goes through the reversible
    // SubjectHiding layer), but a profile suspended before that, or by the old /admin/practitioners/…/suspend route, still needs an exit.
    // It returns to DRAFT, not to what it was: Suspend overwrote the prior Draft/Active (DEC-139 context), so there is nothing honest to
    // restore, and Draft is the state from which the practitioner publishes again (Activate re-checks the discipline invariant).
    public void Reinstate(DateTimeOffset now, PlatformActorId? operatorId = null)
    {
        if (Status != PractitionerStatus.Suspended)
            throw new InvalidOperationException("practitioner.profile_not_suspended");

        Status = PractitionerStatus.Draft;
        AddDomainEvent(new PractitionerProfileReinstated(ActorId, Id, now, operatorId));
    }

    public void Delete()
    {
        if (Status == PractitionerStatus.Deleted)
            throw new InvalidOperationException("practitioner.profile_already_deleted");

        Status = PractitionerStatus.Deleted;
        AddDomainEvent(new PractitionerProfileDeleted(ActorId, Id, DateTimeOffset.UtcNow));
    }

    public void SetLocation(Location location)
    {
        EnsureNotDeleted();
        Location = location;
        AddDomainEvent(new PractitionerLocationSet(ActorId, Id, location.City, DateTimeOffset.UtcNow));
    }

    public void ClearLocation()
    {
        EnsureNotDeleted();
        Location = null;
    }

    public void SetBio(PractitionerBio bio)
    {
        EnsureNotDeleted();
        Bio = bio;
        AddDomainEvent(new PractitionerBioSet(ActorId, Id, DateTimeOffset.UtcNow));
    }

    public void ClearBio()
    {
        EnsureNotDeleted();
        Bio = null;
    }

    // `now` is passed rather than read from a clock so the "not in the future" bound stays a domain
    // decision, not a side effect (the value object owns the lower bound). A future year is a typo, not a
    // practice that has not started.
    public void SetSocialLink(SocialLink link)
    {
        EnsureNotDeleted();

        _socialLinks.RemoveAll(l => l.Network == link.Network);
        _socialLinks.Add(link);
        _socialLinks.Sort((a, b) => a.Network.CompareTo(b.Network));

        AddDomainEvent(new PractitionerSocialLinkSet(ActorId, Id, link.Network, DateTimeOffset.UtcNow));
    }

    // Paired with the setter like every other optional field here (Location, Bio, PracticeSince). Clearing
    // a network the practitioner never set is a no-op rather than a refusal: the editor saves all seven
    // rows every time, and most of them are legitimately empty.
    public void ClearSocialLink(SocialNetwork network)
    {
        EnsureNotDeleted();
        _socialLinks.RemoveAll(l => l.Network == network);
    }

    public void SetPracticeSince(int year, DateTimeOffset now)
    {
        EnsureNotDeleted();
        if (year > now.Year)
            throw new InvalidOperationException("practitioner.practice_since_in_future");
        PracticeSince = new PracticeSince(year);
        AddDomainEvent(new PractitionerPracticeSinceSet(ActorId, Id, year, DateTimeOffset.UtcNow));
    }

    public void ClearPracticeSince()
    {
        EnsureNotDeleted();
        PracticeSince = null;
    }

    // #6311 — the deadline for cancelling a booking on a venue-less class this practitioner owns, the
    // practitioner-side counterpart of Tenant.CancellationWindowHours (#5621): a venue-less class has no
    // studio to hold the setting, so the teacher who owns it does. Zero is a legitimate value (cancel
    // any time before the start); only a negative window is refused.
    public void SetCancellationWindowHours(int hours)
    {
        EnsureNotDeleted();
        if (hours < 0)
            throw new InvalidOperationException("practitioner.invalid_cancellation_window");

        CancellationWindowHours = hours;
    }

    public void SetDefaultClassFormat(ClassFormat? format)
    {
        EnsureNotDeleted();
        DefaultClassFormat = format;
    }

    // A blank value clears the default; anything else must be a valid MeetingLink (DEC-163 item 2).
    public void SetDefaultMeetingLink(string? link)
    {
        EnsureNotDeleted();
        DefaultMeetingLink = string.IsNullOrWhiteSpace(link) ? null : MeetingLink.Create(link).Value;
    }

    public void AddDiscipline(PractitionerDiscipline discipline)
    {
        EnsureNotDeleted();

        if (_disciplines.Any(d => SameName(d.Name, discipline.Name)))
            throw new InvalidOperationException("practitioner.discipline_already_added");

        if (_disciplines.Count >= DisciplineSelectionLimit.Max)
            throw new InvalidOperationException("practitioner.too_many_disciplines");

        if (discipline.IsMain && _disciplines.Count(d => d.IsMain) >= PractitionerDiscipline.MaxMain)
            throw new InvalidOperationException("practitioner.too_many_main_disciplines");

        _disciplines.Add(discipline);
        AddDomainEvent(new DisciplineAdded(ActorId, Id, discipline.WithoutCredential(), DateTimeOffset.UtcNow));
    }

    // #5318 — a profile that already exceeds the cap (grandfathered before it existed) still reads
    // fine: nothing here runs on materialization, only on the next attempt to REPLACE the set. That
    // attempt is refused rather than silently trimmed, same as every other invariant on this
    // aggregate — the owner (or the settings UI proactively) decides which disciplines to drop.
    public void SetDisciplines(IReadOnlyList<PractitionerDiscipline> disciplines)
    {
        EnsureNotDeleted();
        if (disciplines.Count == 0)
            throw new InvalidOperationException("practitioner.at_least_one_discipline_required");

        if (disciplines.Count > DisciplineSelectionLimit.Max)
            throw new InvalidOperationException("practitioner.too_many_disciplines");

        // A caller that only names disciplines (the picker's toggle) must not wipe what the teacher wrote about
        // the ones that stay: an incoming entry with no detail of its own keeps the stored one (D49-D11).
        var next = disciplines
            .Select(d => d.HasDetail ? d : _disciplines.FirstOrDefault(e => SameName(e.Name, d.Name)) is { HasDetail: true } kept
                ? d.WithDetail(kept.IsMain, kept.SinceYear, kept.Credential)
                : d)
            .ToList();

        // A caller that names system disciplines (the picker) never lists the teacher's own ones: they stay (D49-D7).
        var kept = _disciplines.Where(d => d.IsOwn && !next.Any(n => SameName(n.Name, d.Name))).ToList();
        next.AddRange(kept);

        if (next.Count > DisciplineSelectionLimit.Max)
            throw new InvalidOperationException("practitioner.too_many_disciplines");

        if (next.Count(d => d.IsMain) > PractitionerDiscipline.MaxMain)
            throw new InvalidOperationException("practitioner.too_many_main_disciplines");

        _disciplines.Clear();
        _disciplines.AddRange(next);
        foreach (var d in _disciplines)
            AddDomainEvent(new DisciplineAdded(ActorId, Id, d.WithoutCredential(), DateTimeOffset.UtcNow));
    }

    // Replaces the whole set (the editor saves it as one). The four sensitive audiences are refused until the privacy review of
    // DEC-354 is recorded (PractitionerAudiences.Sensitive → Neutral); anything else unknown is refused too.
    public void SetAudiences(IReadOnlyCollection<string> audienceKeys, DateTimeOffset now, bool allowSensitive = false)
    {
        EnsureNotDeleted();

        var keys = audienceKeys.Select(k => k?.Trim() ?? string.Empty).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var key in keys)
        {
            if (!allowSensitive && PractitionerAudiences.Sensitive.Contains(key, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException("practitioner.audience_not_yet_available");

            if (!PractitionerAudiences.All.Contains(key, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException("practitioner.audience_unknown");
        }

        // Stored in the catalogue's own order, so the editor and /p read one order.
        var ordered = PractitionerAudiences.All.Where(n => keys.Contains(n, StringComparer.OrdinalIgnoreCase)).ToList();
        _audiences.Clear();
        _audiences.AddRange(ordered);
        AddDomainEvent(new PractitionerAudiencesSet(ActorId, Id, ordered, now));
    }

    // The teacher's own discipline (D49-D7): at most 5, at most 30 characters, no link or contact in the name, a direction.
    // Whether the name repeats a system discipline and whether the direction exists are the catalogue's to say, so the handler checks them.
    public void AddOwnDiscipline(string name, string directionKey)
    {
        EnsureNotDeleted();

        var text = name?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > PractitionerDiscipline.MaxOwnNameLength || LooksLikeLinkOrContact(text))
            throw new InvalidOperationException("practitioner.own_discipline_name_invalid");

        if (_disciplines.Count(d => d.IsOwn) >= PractitionerDiscipline.MaxOwn)
            throw new InvalidOperationException("practitioner.too_many_own_disciplines");

        AddDiscipline(new PractitionerDiscipline(text, directionKey, DisciplineElement.Earth, isOwn: true));
    }

    // Post-moderation (D49-D7a): a platform administrator takes an own discipline down with a reason. Not the last-discipline rule's
    // business — it is the moderator's act, not the teacher's edit.
    public void TakeDownOwnDiscipline(string disciplineName, string reason, PlatformActorId operatorId, DateTimeOffset now)
    {
        EnsureNotDeleted();

        var index = _disciplines.FindIndex(d => SameName(d.Name, disciplineName));
        if (index < 0)
            throw new InvalidOperationException("practitioner.discipline_not_found");

        if (!_disciplines[index].IsOwn)
            throw new InvalidOperationException("practitioner.discipline_not_own");

        if (reason is null || reason.Trim().Length < PractitionerDiscipline.MinTakedownReasonLength)
            throw new InvalidOperationException("practitioner.takedown_reason_required");

        var taken = _disciplines[index];
        _disciplines.RemoveAt(index);
        AddDomainEvent(new OwnDisciplineTakenDown(ActorId, Id, taken.Name, reason.Trim(), now, operatorId));
    }

    private static bool LooksLikeLinkOrContact(string text) =>
        text.Contains("://", StringComparison.Ordinal)
        || text.Contains("www.", StringComparison.OrdinalIgnoreCase)
        || text.Contains('@')
        || text.Count(char.IsDigit) >= 6;

    // ★ / «з 2012» / «сертифікат або освіта» of one chosen discipline (D49-D11). Replaces all three at once: a
    // cleared field is a null, never «unchanged».
    public void SetDisciplineDetail(string disciplineName, bool isMain, int? sinceYear, string? credential, DateTimeOffset now)
    {
        EnsureNotDeleted();

        var index = _disciplines.FindIndex(d => SameName(d.Name, disciplineName));
        if (index < 0)
            throw new InvalidOperationException("practitioner.discipline_not_found");

        if (sinceYear > now.Year)
            throw new InvalidOperationException("practitioner.discipline_since_year_in_future");

        if (isMain && !_disciplines[index].IsMain && _disciplines.Count(d => d.IsMain) >= PractitionerDiscipline.MaxMain)
            throw new InvalidOperationException("practitioner.too_many_main_disciplines");

        var updated = _disciplines[index].WithDetail(isMain, sinceYear, credential);
        _disciplines[index] = updated;
        AddDomainEvent(new PractitionerDisciplineDetailSet(
            ActorId, Id, updated.Name, updated.IsMain, updated.SinceYear, updated.Credential is not null, now));
    }

    private static bool SameName(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    public void RemoveDiscipline(string disciplineName)
    {
        EnsureNotDeleted();

        var discipline = _disciplines.FirstOrDefault(d =>
            string.Equals(d.Name, disciplineName, StringComparison.OrdinalIgnoreCase));

        if (discipline == default)
            throw new InvalidOperationException("practitioner.discipline_not_found");

        if (_disciplines.Count == 1 && Status == PractitionerStatus.Active)
            throw new InvalidOperationException("practitioner.cannot_remove_last_discipline_while_active");

        _disciplines.Remove(discipline);
        AddDomainEvent(new DisciplineRemoved(ActorId, Id, discipline.WithoutCredential(), DateTimeOffset.UtcNow));
    }

    public void AddGalleryItem(MediaRef item)
    {
        EnsureNotDeleted();

        if (item.IsEmpty)
            throw new InvalidOperationException("practitioner.gallery_item_invalid");

        if (_gallery.Count >= MaxGalleryItems)
            throw new InvalidOperationException("practitioner.gallery_full");

        if (_gallery.Any(g => g.Key == item.Key))
            throw new InvalidOperationException("practitioner.gallery_item_exists");

        _gallery.Add(item);
    }

    public void RemoveGalleryItem(MediaRef item)
    {
        EnsureNotDeleted();

        var existing = _gallery.FirstOrDefault(g => g.Key == item.Key);
        if (existing.IsEmpty)
            throw new InvalidOperationException("practitioner.gallery_item_not_found");

        var cover = CoverKey();
        _gallery.Remove(existing);
        ResetFocusWhenCoverChanged(cover);
    }

    // #9377, DEC-177, D52-P7 — the gallery is an ordered list whose FIRST photo is the cover of the profile hero and the tile the drum opens on; there is no second «default» to keep in step with it. Reordering takes the whole new
    // order and accepts only a permutation of the current photos: it can neither add nor drop one, so «reorder» cannot be used to smuggle
    // an upload past MaxGalleryItems or to delete behind a remove's back.
    public void ReorderGallery(IReadOnlyList<MediaRef> order)
    {
        EnsureNotDeleted();

        if (order.Count != _gallery.Count
            || order.Select(o => o.Key).Distinct(StringComparer.Ordinal).Count() != order.Count
            || order.Any(o => _gallery.All(g => g.Key != o.Key)))
            throw new InvalidOperationException("practitioner.gallery_order_invalid");

        var cover = CoverKey();
        var byKey = _gallery.ToDictionary(g => g.Key, StringComparer.Ordinal);
        _gallery.Clear();
        _gallery.AddRange(order.Select(o => byKey[o.Key]));
        ResetFocusWhenCoverChanged(cover);
    }

    /// <summary>The cover's point of interest. A photo that is not the cover has none, so a gallery with no photo refuses it.</summary>
    public void SetCoverFocus(CoverFocus focus)
    {
        EnsureNotDeleted();

        if (_gallery.Count == 0)
            throw new InvalidOperationException("practitioner.cover_focus_no_cover");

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

    // #6090, DEC-137 §4/§6 — this module's step of an operator-initiated account merge: the retired
    // account's profile moves onto the survivor. Deliberately does NOT call EnsureNotDeleted — a
    // Deleted profile is still a real record that must not be silently dropped by a merge; the merge
    // moves it as-is rather than refusing on a status the merge orchestrator has no reason to police.
    public void MoveToActor(PlatformActorId newActorId)
    {
        var previous = ActorId;
        ActorId = newActorId;
        AddDomainEvent(new PractitionerProfileMovedOnMerge(newActorId, Id, previous, DateTimeOffset.UtcNow));
    }

    /// <summary>The name a profile of a deleted account keeps, as a student profile of one does (#7673): never shown publicly, since the profile is Deleted.</summary>
    public const string ErasedDisplayName = "Видалений обліковий запис";

    /// <summary>Erased with its account (<see cref="EraseForAccountDeletion"/>).</summary>
    public bool IsErased => Status == PractitionerStatus.Deleted && PractitionerSlug.IsTombstone(Slug.Value);

    /// <summary>
    /// #12080 (owner, 04.12) — the account behind this profile was deleted: the profile is Deleted at once, and everything the person wrote about themselves goes with the name — the city, the bio,
    /// the year they started, the meeting link, the social links, the audiences, every discipline with its credentials (an own discipline's name used by another teacher's class lives on in that class's
    /// own text, with no author), and the photos. The slug becomes a tombstone (<see cref="PractitionerSlug.Tombstone"/>) so the old address is free for someone else. The photo FILES are the caller's
    /// to delete, before this (ErasePractitionerProfileHandler). Idempotent: an erased profile is left as it is and raises nothing.
    /// </summary>
    public void EraseForAccountDeletion(DateTimeOffset now)
    {
        if (IsErased)
            return;

        DisplayName = ErasedDisplayName;
        Slug = PractitionerSlug.Tombstone(Id);
        Location = null;
        Bio = null;
        PracticeSince = null;
        DefaultMeetingLink = null;
        _socialLinks.Clear();
        _audiences.Clear();
        _disciplines.Clear();
        _gallery.Clear();
        CoverFocusX = 0.5;
        CoverFocusY = 0.5;
        Status = PractitionerStatus.Deleted;
        AddDomainEvent(new PractitionerProfileDeleted(ActorId, Id, now));
    }

    private void EnsureNotDeleted()
    {
        if (Status == PractitionerStatus.Deleted)
            throw new InvalidOperationException("practitioner.profile_deleted");
    }

    private void AddDomainEvent(object domainEvent) => _domainEvents.Add(domainEvent);
}
