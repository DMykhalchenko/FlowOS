// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Events;
using FlowOS.Modules.CRM.Domain.ValueObjects;
// Aliased: the aggregate exposes a string `Email` property that would shadow the VO type name.
using ContactEmail = FlowOS.BuildingBlocks.Domain.Contact.Email;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.CRM.Domain.Aggregates;

public sealed class Client : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];

    public ClientId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public string FirstName { get; private set; } = string.Empty;
    public string LastName { get; private set; } = string.Empty;
    // Normalized to lowercase — canonical identity key within tenant (INV-CRM-002).
    // DEC-133 (#5894) — null for a client who has only a phone: since DEC-116 (ruling 3 is DEC-117's) the phone is the account
    // key and email is optional recovery, so a phone-keyed person books without one. Null, never an empty
    // string (the #5135 precedent) — uq_clients_tenant_email treats NULLs as distinct, "" would collide.
    // Every write path still requires an email OR a phone, so a client is never unreachable.
    public string? Email { get; private set; }
    public string? Phone { get; private set; }
    public ClientStatus Status { get; private set; } = ClientStatus.Active;
    public string? PrivateNote { get; private set; }
    public bool GdprConsentGiven { get; private set; }
    public DateTimeOffset? GdprConsentAt { get; private set; }

    // DEC-281 item 2 — «Новини простору»: null = no mailings. Cleared on Erase and on withdrawal.
    public MarketingConsent? MarketingConsent { get; private set; }

    // DEC-457 item 4 — when the person refused the mailings; a switch they did not touch never brings them back.
    public DateTimeOffset? MarketingRefusedAt { get; private set; }

    // Idempotent: a second «yes» keeps the first record (its time and wording are what the person saw). One exception: a switch the person turned on themselves replaces one left on.
    public void GiveMarketingConsent(int version, MarketingConsentChannel channel, MarketingConsentBasis basis, DateTimeOffset now)
    {
        if (IsErased)
            throw new InvalidOperationException("crm.client_erased");
        if (basis == MarketingConsentBasis.LeftOn && MarketingRefusedAt is not null)
            return;

        var held = MarketingConsent;
        if (held is not null && !(held.Basis == MarketingConsentBasis.LeftOn && basis == MarketingConsentBasis.TurnedOn))
            return;

        MarketingConsent = new MarketingConsent(now, version, channel, basis);
        MarketingRefusedAt = null;
        if (held is null)
            _events.Add(new ClientMarketingConsentChanged(TenantId, Id, Given: true, now));
    }

    // Takes effect at once and is idempotent: nothing to withdraw raises nothing.
    public void WithdrawMarketingConsent(DateTimeOffset now)
    {
        if (MarketingConsent is null)
            return;

        MarketingConsent = null;
        MarketingRefusedAt = now;
        _events.Add(new ClientMarketingConsentChanged(TenantId, Id, Given: false, now));
    }
    public bool IsErased { get; private set; }

    // WHEN THIS RELATIONSHIP BEGAN (#2542).
    //
    // FlowOS is a platform about earned relationships, and until now it could not say when a single one
    // of them started. Every sibling aggregate carries its moment — a booking has a requested-at, a
    // payment a created-at, a membership a valid-from, an achievement an unlocked-at. The CLIENT — the
    // person the whole trust economy is about — carried none. The only date on it was GdprConsentAt,
    // which is about a consent, not about a relationship.
    //
    // The consequence reached further than a missing column: the CRM roster had no axis to project onto,
    // so it could not become a feed cell (#2540), and «new student» had to be INFERRED from other
    // modules' events rather than read off the person themselves.
    //
    // The moment was never actually unknown — `ClientCreated` has always carried it. The domain knew and
    // nobody wrote it down.
    public DateTimeOffset RelationshipStartedAt { get; private set; }

    // DEC-032: the link to a platform actor. Null for tenant-local clients that have not yet
    // consented to a platform binding. Set by the actor's own action (booking = consent).
    // Never set unilaterally by the studio (anti-capture, Article II).
    public PlatformActorId? LinkedActorId { get; private set; }

    // #13852 — the person who added this record as their child on a family membership. The child has no account, so this is the only thing that
    // ties the card to whoever answers for it: deleting that account erases the card too. It ends when the card gets an account of its own.
    public PlatformActorId? GuardianActorId { get; private set; }

    // DEC-277 D27-S1 — how this person came onto the list. Set once, at creation, by the path that created the
    // record; linking an existing record later (Link) does not change it. Null for a row created before the field
    // existed and not derivable from facts: no chip, not a guessed one.
    public ClientOrigin? Origin { get; private set; }

    // DEC-282 item 5 / DEC-133 — «Записатися без облікового запису» is a path WITHOUT a code: the visitor typed a phone number
    // nobody proved. The space sees «телефон не підтверджено», and an unconfirmed phone is never a dedup key — it neither
    // finds an existing client nor is found by a verified phone later (the host merges by hand, DEC-277). False for every
    // row that predates the flag: those phones were proven by a code, an account or the host's own hand.
    public bool IsPhoneUnconfirmed { get; private set; }

    // #11044 — where Phone came from: true when it is the linked account's confirmed number, copied onto the record and kept in step with the
    // account on every booking (SyncAccountPhone); false when a person at the space typed it, or when there is none. A studio-typed number is
    // never overwritten (the #5503 rule); only a number the account itself supplied follows the account. False for every row that predates the
    // mark — nothing recorded where those phones came from, so they are treated as the space's own and are not rewritten.
    public bool PhoneFromAccount { get; private set; }

    // #7486 — set on the RETIRED side of a merge and nowhere else: the tombstone keeps its id so a late consumer can
    // still resolve it, and this says where to. Null for every client that was never merged away.
    public ClientId? MergedIntoClientId { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();


    public void ClearDomainEvents() => _events.Clear();

    // Required by EF Core for materialization.
    private Client() { }

    private Client(ClientId id, TenantId tenantId, string firstName, string lastName, string? email, string? phone)
    {
        Id = id;
        TenantId = tenantId;
        FirstName = firstName;
        LastName = lastName;
        Email = email;
        Phone = phone;
    }

    // DEC-137/#6123 — Q2/Q3: Create() accepts email-or-phone-or-neither. A host-added participant may
    // carry no contact at all (a named, contact-less record); UpdateProfile/CreateLinked still require
    // at least one (INV-CRM-003 vs. their own DEC-133 "never unreachable" contract — those paths edit or
    // link an already-reachable person, this one may be the first record of someone who isn't yet).
    public static Client Create(
        TenantId tenantId,
        string firstName,
        string lastName,
        string? email = null,
        string? phone = null,
        bool gdprConsentGiven = false,
        bool lastNameOptional = false,
        ClientOrigin? origin = null,
        bool phoneUnconfirmed = false,
        PlatformActorId? guardian = null)
    {
        if (string.IsNullOrWhiteSpace(firstName))
            throw new InvalidOperationException("crm.client_name_required");
        if (!lastNameOptional && string.IsNullOrWhiteSpace(lastName))
            throw new InvalidOperationException("crm.client_name_required");
        if (!gdprConsentGiven)
            throw new InvalidOperationException("crm.gdpr_consent_required");

        var normalizedPhone = NormalizePhone(phone);
        var parsedEmail = ParseOptionalEmail(email);

        // A flag on a phone that is not there would be a claim about nothing.
        if (phoneUnconfirmed && normalizedPhone is null)
            throw new InvalidOperationException("crm.unconfirmed_phone_requires_phone");

        var client = new Client(
            ClientId.New(),
            tenantId,
            firstName.Trim(),
            lastName.Trim(),
            parsedEmail,
            normalizedPhone)
        {
            GdprConsentGiven = true,
            GdprConsentAt = DateTimeOffset.UtcNow,
            RelationshipStartedAt = DateTimeOffset.UtcNow,
            Origin = origin,
            IsPhoneUnconfirmed = phoneUnconfirmed,
            GuardianActorId = guardian
        };

        client._events.Add(new ClientCreated(
            client.TenantId,
            client.Id,
            client.FirstName,
            client.LastName,
            client.Email,
            DateTimeOffset.UtcNow));

        return client;
    }

    // DEC-057/#6365 — a visitor who gives NO personal data at all: not even a name. Contrast #6123's
    // "named, contact-less" record (Create() above), which still requires a real first+last name —
    // this one backs DEC-057's tenant-local surrogate walk-in (`TrustSubjectRef.From(TenantId, ClientId)`),
    // which needs only A ClientId to hang a presence fact off, never a person's identity. FirstName holds
    // an optional, non-identifying display tag for the roster (e.g. "Гість"); LastName is deliberately
    // blank. GdprConsentGiven stays false: nothing personal was collected, so there is nothing to consent
    // to — unlike Create()/CreateLinked(), which always collect at least a name.
    public static Client CreateAnonymousVisitor(TenantId tenantId, string? displayLabel = null)
    {
        var label = string.IsNullOrWhiteSpace(displayLabel) ? "Гість" : displayLabel.Trim();

        var client = new Client(ClientId.New(), tenantId, label, string.Empty, null, null)
        {
            RelationshipStartedAt = DateTimeOffset.UtcNow,
            Origin = ClientOrigin.Guest
        };

        client._events.Add(new ClientCreated(
            client.TenantId,
            client.Id,
            client.FirstName,
            client.LastName,
            client.Email,
            DateTimeOffset.UtcNow));

        return client;
    }

    public void Inactivate()
    {
        if (Status == ClientStatus.Inactive)
            return;

        if (Status == ClientStatus.Blocked)
            throw new InvalidOperationException("crm.client_blocked");

        Status = ClientStatus.Inactive;
        _events.Add(new ClientInactivated(TenantId, Id, DateTimeOffset.UtcNow));
    }

    // «Inactive» is not terminal: a host reactivates a client they deactivated (#6621). Blocked stays a
    // hard stop, mirroring Inactivate — a block is lifted by its own act, not smuggled in through this one.
    public void Reactivate()
    {
        if (Status == ClientStatus.Active)
            return;

        if (Status == ClientStatus.Blocked)
            throw new InvalidOperationException("crm.client_blocked");

        Status = ClientStatus.Active;
        _events.Add(new ClientReactivated(TenantId, Id, DateTimeOffset.UtcNow));
    }

    public void UpdateProfile(string firstName, string lastName, string? email, string? phone)
    {
        if (IsErased)
            throw new InvalidOperationException("crm.client_erased");
        if (string.IsNullOrWhiteSpace(firstName))
            throw new InvalidOperationException("crm.client_name_required");
        // #14178 — a card that never had a last name may be saved without one; a last name that is there is not lost by a blank field.
        if (string.IsNullOrWhiteSpace(lastName) && !string.IsNullOrWhiteSpace(LastName))
            throw new InvalidOperationException("crm.client_name_required");

        var normalizedPhone = NormalizePhone(phone);
        // DEC-133 — a client booked by phone alone has no email, and the studio must still be able to
        // correct their name without inventing one. DEC-432 — a linked client is reached through its account, so it may hold neither.
        var parsedEmail = LinkedActorId is null ? ParseOptionalEmail(email, normalizedPhone) : ParseOptionalEmail(email);

        FirstName = firstName.Trim();
        LastName = lastName?.Trim() ?? string.Empty;
        Email = parsedEmail;
        // A number the space typed or changed is the space's own from here on; the same number left as it was keeps its source.
        if (normalizedPhone != Phone)
            PhoneFromAccount = false;
        Phone = normalizedPhone;
    }

    // #5795 — canonicalizes an already-present Phone value (a startup backfill concern), without
    // touching the rest of the profile. UpdateProfile also re-validates name/email, which are
    // unrelated to this fix and would risk failing an otherwise-safe backfill on unrelated legacy
    // data. The caller has already resolved `canonicalPhone` to true E.164 (via AccountPhoneKey,
    // which — unlike this aggregate's own PhoneNumber VO — can add a missing country code); this
    // still routes it through NormalizePhone rather than assigning directly, so every write to
    // Phone goes through the same validation as every other one.
    public void CanonicalizePhone(string canonicalPhone)
    {
        if (IsErased || string.IsNullOrWhiteSpace(Phone))
            return;

        Phone = NormalizePhone(canonicalPhone);
    }

    // A blank email is absent, never required by itself; a non-blank one must still parse (INV-CRM-003).
    private static string? ParseOptionalEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return null;

        if (!ContactEmail.TryCreate(email, out var parsedEmail))
            throw new InvalidOperationException("crm.client_email_invalid");
        return parsedEmail.Value;
    }

    // Email or phone, at least one — for UpdateProfile of a client with no account, which must not leave them unreachable (DEC-133).
    // Create() does not use this overload: a host-added participant may carry neither (INV-CRM-003); nor does a linked client, whom
    // its account reaches (DEC-432).
    private static string? ParseOptionalEmail(string? email, string? normalizedPhone)
    {
        var parsedEmail = ParseOptionalEmail(email);
        if (parsedEmail is null && normalizedPhone is null)
            throw new InvalidOperationException("crm.client_email_required");
        return parsedEmail;
    }

    // Optional contact phone: blank → null; otherwise validated/normalized via the shared VO.
    private static string? NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
            return null;
        if (!PhoneNumber.TryCreate(phone, out var parsed))
            throw new InvalidOperationException("crm.client_phone_invalid");

        return parsed.Value;
    }

    // Google v2 G1 (#10255) — «Обʼєднати» in the student import: a person the file repeats from the space gets the contact fields they lack. A field that
    // is filled is never overwritten (the design chat's rule, 12.11); a value that does not parse is refused like anywhere else.
    public void FillEmptyContact(string? email, string? phone)
    {
        if (IsErased)
            throw new InvalidOperationException("crm.client_erased");

        if (Email is null)
            Email = ParseOptionalEmail(email);
        if (Phone is null)
            Phone = NormalizePhone(phone);
    }

    public void SetNote(string? note)
    {
        if (IsErased)
            throw new InvalidOperationException("crm.client_erased");

        PrivateNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }

    public void Block()
    {
        if (Status == ClientStatus.Blocked)
            return;

        Status = ClientStatus.Blocked;
        _events.Add(new ClientBlocked(TenantId, Id, DateTimeOffset.UtcNow));
    }

    // A block is lifted by its own act (Reactivate refuses a blocked client). The client comes back Active:
    // the status held before the block is not remembered, and a host who unblocks someone means to work with them.
    public void Unblock()
    {
        if (Status != ClientStatus.Blocked)
            return;

        Status = ClientStatus.Active;
        _events.Add(new ClientUnblocked(TenantId, Id, DateTimeOffset.UtcNow));
    }

    // DEC-032: creates a minimal client for a platform actor's own booking action.
    // The booking = consent; gdprConsentGiven is set to true because the authenticated action
    // constitutes consent.
    //
    // `displayName` is the actor's own StudentProfile/PractitionerProfile.DisplayName, resolved by the
    // caller (a Web-layer composition-root concern — CRM does not reach into Relationships, see
    // FollowClient.ResolveDisplayNameAsync for the same read). Only when the actor has set NEITHER
    // profile's name does this fall back to the email local part — a name derived from an address is
    // better than none, but it was, until #5017, the ONLY name this constructor ever produced, so a
    // roster with a real display name on file still showed an email fragment.
    //
    // DEC-133 (#5894) — `email` is optional when `phone` is present: a phone-keyed account (DEC-116) has
    // none, and booking must not demand one. A present-but-malformed email is still refused.
    public static Client CreateLinked(TenantId tenantId, PlatformActorId actorId, string? email, string? displayName = null, string? phone = null, ClientOrigin? origin = null)
    {
        // DEC-432 (#12166) — a person who books from an account is reached through that account (in-app, a confirmed e-mail, a bound
        // Telegram), so a Telegram-keyed account with neither an e-mail nor a phone still gets a card; DEC-133's «one of the two» is for
        // a person the space has no other way to reach.
        var normalizedPhone = NormalizePhone(phone);
        var parsedEmail = ParseOptionalEmail(email);

        string firstName;
        string lastName;
        if (!string.IsNullOrWhiteSpace(displayName))
        {
            var trimmed = displayName.Trim();
            var spaceIndex = trimmed.IndexOf(' ');
            firstName = spaceIndex < 0 ? trimmed : trimmed[..spaceIndex];
            lastName = spaceIndex < 0 ? string.Empty : trimmed[(spaceIndex + 1)..].Trim();
        }
        else
        {
            // With no name, no e-mail and no phone there is nothing to call the card by; the caller passes the account's name.
            firstName = parsedEmail?.Split('@')[0] ?? normalizedPhone ?? throw new InvalidOperationException("crm.client_name_required");
            lastName = string.Empty;
        }

        var client = new Client(
            ClientId.New(),
            tenantId,
            firstName,
            lastName,
            parsedEmail,
            normalizedPhone)
        {
            GdprConsentGiven = true,
            GdprConsentAt = DateTimeOffset.UtcNow,
            RelationshipStartedAt = DateTimeOffset.UtcNow,
            LinkedActorId = actorId,
            Origin = origin,
            PhoneFromAccount = normalizedPhone is not null
        };

        client._events.Add(new ClientCreated(
            client.TenantId,
            client.Id,
            client.FirstName,
            client.LastName,
            client.Email,
            DateTimeOffset.UtcNow));

        return client;
    }

    // #8286 step 2b — fills the origin of a row that predates the field, from facts read elsewhere. Only an EMPTY origin is ever filled: one a creating path
    // recorded is the truth and is never overwritten, and an erased client has nothing to say about where they came from. Returns whether it changed.
    public bool RecordOriginIfUnknown(ClientOrigin origin)
    {
        if (Origin is not null || IsErased)
            return false;

        Origin = origin;
        return true;
    }

    // DEC-032: links an existing unlinked tenant-local client to a platform actor.
    // Idempotent when called with the same actor. Rejects relinking to a different actor.
    //
    // #5503: `phone` is the actor's own confirmed platform number, backfilled onto the CRM record only
    // when this Client has none of its own — a self-registered client usually has nothing here, since
    // nobody at the studio ever typed a number in. A studio-entered Phone is left untouched: it is the
    // studio's field to edit from here on (see ResolveOrCreateLinkedClientCommand), and a stale platform
    // number is worse than a field this fix declines to touch. Link itself copies once; keeping a number that
    // CAME from the account current is SyncAccountPhone's job (#11044), which a read-through was rejected for.
    public void Link(PlatformActorId actorId, string? phone = null)
    {
        if (IsErased)
            throw new InvalidOperationException("crm.client_erased");
        if (LinkedActorId is not null && LinkedActorId != actorId)
            throw new InvalidOperationException("crm.client_already_linked_to_different_actor");
        // #8596, INV-CRM-004 — only a NEW link is refused for a blocked client. A re-link to the SAME actor stays
        // allowed: BackfillClientPhoneHandler re-invokes Link on an existing link to fill a missing phone.
        if (LinkedActorId is null && Status == ClientStatus.Blocked)
            throw new InvalidOperationException("crm.client_blocked");

        LinkedActorId = actorId;
        GuardianActorId = null;

        if (string.IsNullOrWhiteSpace(Phone) && !string.IsNullOrWhiteSpace(phone))
        {
            Phone = NormalizePhone(phone);
            PhoneFromAccount = Phone is not null;
        }
    }

    // #12862 — the actor this client is linked to no longer exists (its account was purged while the studio kept the record),
    // so the link points at nothing and would refuse every other person who books with this email. The caller proves the
    // actor is gone; the client keeps its name, history and consents, and is linked again by Link.
    public void ReleaseLinkToMissingActor()
    {
        if (LinkedActorId is null)
            throw new InvalidOperationException("crm.client_not_linked");
        // The refusals Link makes for a NEW link are asked before anything moves, so a refused relink leaves the tracked client as it was.
        if (IsErased)
            throw new InvalidOperationException("crm.client_erased");
        if (Status == ClientStatus.Blocked)
            throw new InvalidOperationException("crm.client_blocked");
        LinkedActorId = null;
    }

    // #11044 — the account's confirmed phone, handed in on EVERY booking of an already linked client (ResolveOrCreateLinkedClientHandler step 1):
    // a person who booked first without a phone and added and confirmed one in the account since would otherwise stay phone-less on the record
    // for good. A blank Phone is filled; a number that came from the account earlier (PhoneFromAccount) follows the account to its newest one;
    // a number the space typed is never touched, and an unconfirmed one is not handed in at all (DEC-133). Returns whether the record changed,
    // so the caller saves only then. A value that does not parse changes nothing: it is not guessed at.
    public bool SyncAccountPhone(string? confirmedAccountPhone)
    {
        if (IsErased || LinkedActorId is null || string.IsNullOrWhiteSpace(confirmedAccountPhone))
            return false;

        if (!PhoneNumber.TryCreate(confirmedAccountPhone, out var parsed))
            return false;

        var normalized = parsed.Value;
        if (normalized == Phone)
            return false;

        if (!string.IsNullOrWhiteSpace(Phone) && !PhoneFromAccount)
            return false;

        Phone = normalized;
        PhoneFromAccount = true;
        IsPhoneUnconfirmed = false;
        return true;
    }

    // #8596, INV-CRM-004 — the rules for issuing a student invitation (#2168), kept with the aggregate they
    // describe. Same refusals the invite handler used to spell out itself.
    public void EnsureCanBeInvitedAsStudent()
    {
        if (IsErased)
            throw new InvalidOperationException("crm.client_erased");
        if (Status == ClientStatus.Blocked)
            throw new InvalidOperationException("crm.client_blocked");
        if (LinkedActorId is not null)
            throw new InvalidOperationException("crm.client_already_linked");
    }

    // #6091, DEC-137 §4/§6 — this module's step of an operator-initiated account merge: re-point
    // linked_actor_id from the retired account onto the survivor. Deliberately separate from Link
    // (above): Link refuses a relink to a DIFFERENT actor by design (anti-capture — a studio must
    // not silently reassign a client's link), but a merge's whole point is to move the retired
    // actor's own link onto their own survivor account, so that refusal does not apply here.
    public void MoveLinkedActorOnMerge(PlatformActorId newActorId)
    {
        var previous = LinkedActorId ?? newActorId;
        LinkedActorId = newActorId;
        _events.Add(new ClientLinkedActorMovedOnMerge(TenantId, Id, newActorId, previous, DateTimeOffset.UtcNow));
    }

    // #13852 — a child taken off a membership keeps the tie to the person who added them. A card with its own account answers for itself.
    public void RecordGuardian(PlatformActorId guardian)
    {
        if (!IsErased && LinkedActorId is null)
            GuardianActorId = guardian;
    }

    public void MoveGuardianOnMerge(PlatformActorId newGuardian)
    {
        if (GuardianActorId is not null)
            GuardianActorId = newGuardian;
    }

    public void Erase(DateTimeOffset now)
    {
        if (IsErased)
            return;

        var linkedActorId = LinkedActorId;
        FirstName = "[erased]";
        LastName = "[erased]";
        // Per-client: uq_clients_tenant_email is unique on (tenant_id, email), so a shared literal fails the second erase.
        Email = $"erased+{Id.Value:N}@flowos.invalid";
        Phone = null;
        PhoneFromAccount = false;
        LinkedActorId = null;
        GuardianActorId = null;
        PrivateNote = null;
        MarketingConsent = null;
        MarketingRefusedAt = null;
        IsErased = true;
        _events.Add(new ClientDataErased(TenantId, Id, now, linkedActorId));
    }

    // #7486 / DEC-277 item 5 — the host folds `retired` into this client (the survivor). The retired record is not
    // deleted: it becomes an anonymised tombstone pointing here, because a consumer that was slow to move its rows
    // must still resolve the id. A merge is not reversible, so every refusal happens BEFORE anything changes.
    //
    // What the survivor takes from the retired record, all in this one change so a failed save loses nothing: a phone it lacks
    // (with the retired record's «not confirmed» flag, DEC-282 item 5), the earlier relationship start, and a line in its
    // private note with the retired name, email, date and note — the email lives there because it is unique in the tenant
    // until the tombstone is saved, so it cannot move onto the survivor in the same save. Marketing consent is NOT carried; a refusal
    // is (DEC-457), unless the person turned the switch on themselves on the card that stays.
    public void MergeFrom(Client retired, DateTimeOffset now)
    {
        if (MergeRefusal(this, retired) is { } refusal)
            throw new InvalidOperationException(refusal);

        var contact = string.IsNullOrWhiteSpace(retired.Email) ? string.Empty : $" <{retired.Email}>";
        if (!string.IsNullOrWhiteSpace(retired.PrivateNote) || contact.Length > 0)
        {
            var line = $"{retired.FirstName} {retired.LastName}".Trim() + contact + $", {now:yyyy-MM-dd}"
                + (string.IsNullOrWhiteSpace(retired.PrivateNote) ? string.Empty : $": {retired.PrivateNote}");
            PrivateNote = string.IsNullOrWhiteSpace(PrivateNote) ? line : PrivateNote + "\n\n" + line;
        }

        if (Phone is null && retired.Phone is not null)
        {
            Phone = retired.Phone;
            IsPhoneUnconfirmed = retired.IsPhoneUnconfirmed;
            PhoneFromAccount = retired.PhoneFromAccount;
        }

        if (retired.RelationshipStartedAt < RelationshipStartedAt)
            RelationshipStartedAt = retired.RelationshipStartedAt;

        // The later act wins: a switch turned on after the refusal stays, one turned on before it does not.
        if (retired.MarketingRefusedAt is { } refused
            && (MarketingConsent is not { Basis: MarketingConsentBasis.TurnedOn } turnedOn || turnedOn.GivenAtUtc < refused))
        {
            if (MarketingConsent is not null)
                _events.Add(new ClientMarketingConsentChanged(TenantId, Id, Given: false, now));
            MarketingConsent = null;
            MarketingRefusedAt = MarketingRefusedAt > refused ? MarketingRefusedAt : refused;
        }

        var retiredActorId = retired.LinkedActorId;
        // The same child under two cards stays somebody's child; a card with an account is nobody's.
        GuardianActorId = LinkedActorId is null ? GuardianActorId ?? retired.GuardianActorId : null;
        retired.BecomeTombstone(Id);
        _events.Add(new ClientsMerged(TenantId, Id, retired.Id, now, retiredActorId));
    }

    /// <summary>
    /// #7486 — which card stays when the host folds two cards together (D52-X15): the one with an account, always; when
    /// neither has one, the card the host started from. The picker draws «Залишиться» / «Приєднається» from this, so it
    /// never offers a pair the other way round.
    /// </summary>
    public static (Client Survivor, Client Retired) MergeRoles(Client startedFrom, Client other) =>
        startedFrom.LinkedActorId is null && other.LinkedActorId is not null ? (other, startedFrom) : (startedFrom, other);

    /// <summary>
    /// #7486 — why <see cref="MergeFrom"/> would refuse this pair, or null when it would not. One list of rules, read by
    /// the merge itself and by the host's picker, which leaves a refused card out of the list (D52-X15).
    /// </summary>
    public static string? MergeRefusal(Client survivor, Client retired)
    {
        if (retired.TenantId != survivor.TenantId)
            return "crm.client_not_found";
        if (retired.Id == survivor.Id)
            return "crm.merge_same_client";
        if (retired.MergedIntoClientId is not null || survivor.MergedIntoClientId is not null)
            return "crm.client_already_merged";
        if (survivor.IsErased || retired.IsErased)
            return "crm.client_erased";

        // A linked client is never merged into a different actor (anti-capture, DEC-133): the survivor must carry
        // the retired client's own link, or the merge would orphan the person's account from this space.
        if (retired.LinkedActorId is { } retiredActor)
        {
            if (survivor.LinkedActorId is null)
                return "crm.merge_survivor_not_linked";
            if (survivor.LinkedActorId != retiredActor)
                return "crm.merge_actors_differ";
        }

        // A block is a decision about a person; folding a blocked client into an unblocked one would lift it.
        if (retired.Status == ClientStatus.Blocked && survivor.Status != ClientStatus.Blocked)
            return "crm.merge_blocked_into_active";

        return null;
    }

    private void BecomeTombstone(ClientId survivor)
    {
        FirstName = "[merged]";
        LastName = "[merged]";
        // Per-client for the same reason as Erase: uq_clients_tenant_email is unique on (tenant_id, email).
        Email = $"merged+{Id.Value:N}@flowos.invalid";
        Phone = null;
        PhoneFromAccount = false;
        LinkedActorId = null;
        GuardianActorId = null;
        PrivateNote = null;
        MarketingConsent = null;
        MarketingRefusedAt = null;
        IsErased = true;
        MergedIntoClientId = survivor;
    }
}
