// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Modules.Platform.Domain.Identity;

public sealed class FlowOSUser : IdentityUser<Guid>
{
    // Null for platform-scoped users (PlatformOwner, PlatformAdmin, etc.).
    // Non-null for studio users scoped to a specific tenant.
    public TenantId? TenantId { get; private set; }

    // First-touch UTM/referrer attribution captured client-side before this account existed
    // (docs/architecture/seo-analytics-attribution.md). Null when the visitor arrived with no
    // campaign context (direct/organic) or the capture utility never ran (e.g. seeded accounts).
    public AttributionInfo? Attribution { get; private set; }

    // No longer read or written: there is no active role (D52-N1, DEC-395, #9332), so nothing stores the facet a person wore. The column stays
    // because it holds production data and dropping it is its own decision and migration; the privacy export still names what is stored.
    public string? ActiveFacetRole { get; private set; }

    // A FACE BELONGS TO THE PERSON, NOT TO ONE OF THEIR ROLES (#2666).
    //
    // The avatar used to hang off `PractitionerProfile` — and a student has no practitioner profile, so a
    // student could not have an avatar at all. Not "the upload failed": there was nowhere to put one, the
    // student hero read `AvatarRef: null` as a literal, and the page rendered no control to press. A door
    // that was never built.
    //
    // The image was already the person's: the practitioner path uploads it under
    // `MediaScope.ForPlatform(actorId)` — platform-scoped, keyed to the human. Only the POINTER was filed
    // under a role. This is where the pointer belongs, next to `ActiveFacetRole`, and for the same reason:
    // a teacher is still the same person on their phone, and the same person when they are being a student.
    //
    // The practitioner's own avatar is deliberately left where it is for now. Whether a teacher's public
    // photo should be a separate PROFESSIONAL face or collapse into this one is a product question, not a
    // modelling accident — asked as #2681. This change is correct under either answer.
    public string? AvatarRef { get; private set; }

    // #7553 / DEC-301 — when the account was registered. Stamped by the database on insert (a column default),
    // so no factory takes a clock; NULL for every account that existed before the column did, because no exact
    // source of that time is held anywhere — the weekly panel counts only rows that carry it and says «невідомо»
    // until a full week of them exists. Never written by the application.
    public DateTimeOffset? CreatedAtUtc { get; private set; }

    // #4521 — the Facebook app-scoped user id, RETAINED past a deauthorisation and for one purpose only.
    //
    // Meta fires two callbacks when a person removes the app AND asks for their data to be deleted, in no
    // guaranteed order. The deletion callback's ONLY key to find the account is the AspNetUserLogins row
    // (`FindByLoginAsync`), so if the deauthorize callback lands first and removes that row, the erasure
    // request that follows resolves to nobody, opens no PrivacyRequest, and still hands Meta a
    // confirmation code — a GDPR erasure that silently does nothing, on the most common path there is.
    //
    // Keeping one identifier after the person disconnected is a deliberate trade, made by the owner
    // (2026-08-26): it is retained SOLELY so a later erasure can still be honoured, which is the
    // obligation that justifies it. It is cleared the moment that purpose is served — see
    // ClearFacebookDeauthorization, called once the deletion request is open.
    public string? DeauthorizedFacebookUserId { get; private set; }

    // #4789 — an optional, unverified, informational link the person supplies about themselves. Person-
    // level (not per-facet, unlike PractitionerProfile.Bio), additive-only: it carries no verification
    // semantics and gates no booking/enrollment path.
    public SocialMediaLink? SocialMediaLink { get; private set; }

    // #5619 — owner ruling 2026-09-14: an account with no passkey is offered one on its first screen
    // after sign-in, and if closed, offered again at the next sign-in but no more than once per 7 days.
    // Null means "never dismissed, or the floor has already passed" is NOT what this field says — it
    // says "no active dismissal is on record". The 7-day floor itself is a value the offering surface
    // computes (now + 7 days) and hands in; the domain holds the resulting instant, not the rule.
    //
    // Stored ON THE ACCOUNT rather than client-side (unlike InstallPrompt's localStorage) because the
    // owner ruling requires it survive a device change — the whole point of a passkey offer is reaching
    // someone who signs in from more than one device.
    public DateTimeOffset? PasskeyOfferDismissedUntil { get; private set; }

    // #8764 (owner 2026-10-27) — when this person last looked at «Що нового». The count on the account screen is the changelog entries
    // published after it, and opening «Що нового» sets it to now. Null means the baseline was never taken: the first read of the count
    // takes it (there is no registration date on the account to count from), so a person is not shown the whole history as «new».
    // On the account, like PasskeyOfferDismissedUntil, so it follows the person across devices.
    public DateTimeOffset? WhatsNewViewedAt { get; private set; }

    // DEC-432 / D52-X63k (#12166) — the way this account was created with when the key does not say it: an e-mail key is born from Google OR
    // Facebook, and only this records which. That way is «основний» in «Безпека» and is never removed (SignInWays.Primary). Written once at
    // birth; null for every account born before it, whose primary way is read from what it holds (SignInWaysReader.PrimaryOf).
    public SignInWay? SignedUpWith { get; private set; }

    // D32-A6 (#13571) — continuing past the name step of a new account accepts both platform documents. The door it was done through is the account's
    // own (SignedUpWith, or what its key says). Null for an account that never passed the step or passed it while a document had no published edition.
    public int? AcceptedTermsVersion { get; private set; }
    public int? AcceptedPolicyVersion { get; private set; }
    public DateTimeOffset? DocumentsAcceptedAtUtc { get; private set; }

    // #5423 — THIS ACCOUNT IS NOT A PERSON. Null for everyone real, which is almost every row; a
    // non-empty reason means the platform itself operates this account (the E2E harness, an operator
    // login, the mailbox behind a public address).
    //
    // It is one nullable field rather than a bool beside a reason because the pair has an unusable
    // fourth state — marked internal with no reason given — and a marker nobody can explain is how the
    // next person talks themselves into removing it. Presence IS the mark.
    //
    // It is NOT derived from the address, deliberately. `syntez@flowos.in.ua` is the reference studio's
    // host: a real person on the same domain as two service accounts. A domain rule would hide them,
    // which is worse than the defect it would fix, and this field exists so nobody has to reach for one.
    //
    // It is also NOT `Status.Suspended`. Suspension is a moderation ACTION someone must remember to
    // take, and #4859/#4888 shipped exactly that path — the same two accounts were still public a week
    // after it merged. This says what the account IS, so every listing surface can exclude it without
    // anyone intervening.
    public string? InternalAccountReason { get; private set; }

    // Reading nothing else about the account: an internal account is internal because it is operated by
    // the platform, not because of its address, its roles, or its profile status.
    public bool IsInternal => InternalAccountReason is not null;

    // #5976 / DEC-141 — an OPERATOR locked this account. Distinct from Identity's own brute-force lockout
    // (5 failed attempts, 15 minutes), which sets no kind and no reason: the sign-in door tells the two
    // apart by these fields, never by the lockout end alone, because «try again in 15 minutes» is true
    // for one and false for the other.
    //
    // Kind and reason are set together and cleared together; presence of the kind IS the lock, so there
    // is no third field to disagree with them. The reason is OPERATOR-ONLY for a Compromise lock — the
    // person is never shown it — and is shown to the person for a Violation lock.
    public AccountLockKind? OperatorLockKind { get; private set; }

    public string? OperatorLockReason { get; private set; }

    public bool IsOperatorLocked => OperatorLockKind is not null;

    // DEC-401 / #10222 — a REVIEW ACCOUNT: an account a platform admin made for an external reviewer (Meta
    // App Review) who has no phone number to give the door. Presence of the expiry IS the status, so there
    // is no second flag to disagree with it. It is a scoped exception to DEC-116 (the account key is the
    // phone), not a new kind of key: the account still signs in by email + password only, and the
    // exemption below is bounded in time.
    public DateTimeOffset? ReviewAccountExpiresAt { get; private set; }

    public bool IsReviewAccount => ReviewAccountExpiresAt is not null;

    // #5975, action A / DEC-137 §4 — presence means this account row was the RETIRED side of an account
    // merge: kept, disabled, its keys freed, so the merge audit entry's account id keeps resolving to
    // something (DEC-137 §4's own wording). Deliberately a separate field from OperatorLockKind: a merged
    // account did nothing wrong and is not shown the account-controls "locked" pill — it is a different
    // fact (DEC-137 §2: no undo, so this is permanent in a way an operator lock is not).
    public Guid? RetiredByMergeId { get; private set; }

    public bool IsRetiredByMerge => RetiredByMergeId is not null;

    // #7005 / DEC-137 §9 — presence means this row was an EMPTY phone-keyed duplicate that gave up its keys
    // WITHOUT a merge (no survivor, no AccountMerge row). Its own field, not RetiredByMergeId: a release is
    // a different fact from a merge-retire, and the id here is the operator action's (the audit entry's).
    public Guid? KeysReleasedByActionId { get; private set; }

    public bool IsKeysReleased => KeysReleasedByActionId is not null;

    // Identity's lockout is an END instant, and «indefinite» has no representation of its own. A fixed
    // far-future date rather than DateTimeOffset.MaxValue: MaxValue rounds up past the year 9999 when the
    // provider truncates to its own precision, which is a write that fails only against a real database.
    private static readonly DateTimeOffset LockedIndefinitely = new(9999, 12, 31, 0, 0, 0, TimeSpan.Zero);

    private FlowOSUser() { }

    // #5135 — THE PHONE IS THE ACCOUNT KEY, and the email is not (DEC-116/DEC-117). `UserName` carries
    // the canonical phone, which is what makes the key unique for free: Identity already holds a unique
    // index on `NormalizedUserName`, so no second index and no RequireUniquePhoneNumber of our own.
    // Sign-in needed no change either — `PasswordSignInAsync` resolves by `NormalizedUserName` and was
    // key-agnostic all along.
    //
    // Taken as an `AccountPhoneKey` rather than a `string` deliberately (Zenbook's ask on #5135): an
    // account with a non-canonical number then cannot be constructed AT ALL, instead of being possible
    // and merely discouraged by a comment. The type does what the comment could not.
    //
    // The email is optional and stays a contact field. Nothing may treat its absence as an error — see
    // the FindByEmailAsync callers audited in this change.
    //
    // ABSENCE IS NORMALIZED TO NULL HERE, and that is not tidiness. The filtered unique index on
    // NormalizedEmail excludes NULL only: an empty string is an ordinary value in it, so two accounts
    // created with "" collide with each other while the first one passes. A caller with no email to give
    // — the Telegram door, which has none at all — would otherwise hand over "" and the SECOND such
    // account would die on the index. A defect that appears only with the second user is invisible on a
    // stand holding one test account (found by Zenbook on real PostgreSQL, reviewing #5152; the
    // in-memory provider enforces no unique index and could not have shown it).
    //
    // Same argument as the phone being an AccountPhoneKey rather than a string: the type, not the
    // caller's discipline, is what makes the wrong value unrepresentable.
    public static FlowOSUser CreatePlatformUser(
        AccountPhoneKey phone, string? email = null, AttributionInfo? attribution = null) =>
        new()
        {
            Id = Guid.NewGuid(),
            Email = NormalizeOptionalEmail(email),
            UserName = phone.Value,
            PhoneNumber = phone.Value,
            Attribution = attribution
        };

    // DEC-401 / #10222 — the one account that has NO phone: keyed by its email, because a review account is for a
    // reviewer who has no number to give the door (DEC-116's key is the phone for everyone else). It is created
    // UNMARKED and carries no password here; the caller sets the hash and marks it in the same unit of work, so no
    // phone-less ordinary account can ever be saved — MarkAsReviewAccount refuses an account with no password.
    public static FlowOSUser CreateReviewAccount(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
            throw new InvalidOperationException("user.review_account_email_required");

        var trimmed = email.Trim();
        return new() { Id = Guid.NewGuid(), Email = trimmed, UserName = trimmed };
    }

    // DEC-432 (#12166, D52-X63h) — an account born WITHOUT a phone, keyed by the address Google (or Facebook) has already proved. The address is
    // the key and the contact at once, and it is confirmed at birth: the provider's proof is the confirmation, so `EmailConfirmed` is not a promise
    // still to keep. The caller asks the conflict question first (an account that already holds this address signs in instead, #5191).
    public static FlowOSUser CreateEmailKeyedUser(string confirmedEmail, AttributionInfo? attribution = null, SignInWay? signedUpWith = null)
    {
        if (string.IsNullOrWhiteSpace(confirmedEmail) || !confirmedEmail.Contains('@', StringComparison.Ordinal))
            throw new InvalidOperationException("user.email_key_invalid");

        var email = confirmedEmail.Trim();
        return new() { Id = Guid.NewGuid(), Email = email, EmailConfirmed = true, UserName = email, Attribution = attribution, SignedUpWith = signedUpWith };
    }

    // DEC-432 — an account born from the platform bot's sign-in, keyed by the Telegram user id Telegram vouched for. No phone and no e-mail: the
    // person adds them later in «Профіль → Безпека» (D52-X63i: Telegram does not ask for the contact).
    public static FlowOSUser CreateTelegramKeyedUser(long telegramUserId, AttributionInfo? attribution = null)
    {
        if (telegramUserId <= 0)
            throw new InvalidOperationException("user.telegram_key_invalid");

        return new() { Id = Guid.NewGuid(), UserName = TelegramKey(telegramUserId), Attribution = attribution };
    }

    // `tg-` and not `tg:` — Identity's default user-name alphabet has no colon. A phone key starts with `+` and an e-mail key carries `@`, so the
    // three never overlap.
    public const string TelegramKeyPrefix = "tg-";

    public static string TelegramKey(long telegramUserId) =>
        TelegramKeyPrefix + telegramUserId.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public AccountKeyKind KeyKind => UserName switch
    {
        { } key when TelegramUserIdOf(key) is not null => AccountKeyKind.Telegram,
        { } key when key.Contains('@', StringComparison.Ordinal) => AccountKeyKind.Email,
        _ => AccountKeyKind.Phone,
    };

    // DEC-432 item 3 — the shell's hard gate holds an account with NO confirmed key, not an account with no phone. A phone key is confirmed when its
    // number is; an e-mail key when its address is, and never for a review account (DEC-401 keeps its own, time-limited exemption claim); a Telegram
    // key is confirmed by its birth, since only Telegram's own sign-in can produce it, and the claims factory also asks that its
    // id is still actively bound to this account (the binding lives in the Telegram module, out of the domain's sight).
    public bool HoldsConfirmedKey => KeyKind switch
    {
        AccountKeyKind.Email => EmailConfirmed && !IsReviewAccount && string.Equals(Email, UserName, StringComparison.OrdinalIgnoreCase),
        AccountKeyKind.Telegram => true,
        _ => PhoneNumberConfirmed,
    };

    /// <summary>The Telegram id of a Telegram key, or null for any other key. Only the prefix followed by digits alone is a
    /// Telegram key: an address like <c>tg-anna@company.com</c> is an e-mail key (found in review of #12171).</summary>
    public long? TelegramKeyId => TelegramUserIdOf(UserName);

    private static long? TelegramUserIdOf(string? key) =>
        key is not null
        && key.StartsWith(TelegramKeyPrefix, StringComparison.Ordinal)
        && key.Length > TelegramKeyPrefix.Length
        && key.AsSpan(TelegramKeyPrefix.Length).IndexOfAnyExceptInRange('0', '9') < 0
        && long.TryParse(key.AsSpan(TelegramKeyPrefix.Length), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id)
        && id > 0
            ? id
            : null;

    public static FlowOSUser CreateTenantUser(
        AccountPhoneKey phone, TenantId tenantId, string? email = null, AttributionInfo? attribution = null) =>
        new()
        {
            Id = Guid.NewGuid(),
            Email = NormalizeOptionalEmail(email),
            UserName = phone.Value,
            PhoneNumber = phone.Value,
            TenantId = tenantId,
            Attribution = attribution
        };

    // DEC-365 (#7378) — «Це не я»: the number somebody typed into this profile is not the owner's. It is taken out and is free again; `UserName` is left
    // alone (it is not the number). Idempotent: an account that no longer holds it has nothing to release.
    public void ReleaseClaimedPhone(AccountPhoneKey phone)
    {
        if (!HoldsPhone(phone))
            return;

        PhoneNumber = null;
        PhoneNumberConfirmed = false;
    }

    // The stored spelling may be a local form (two production rows were, #5405), so the comparison is canonical, not textual.
    public bool HoldsPhone(AccountPhoneKey phone) =>
        AccountPhoneKey.TryCreate(PhoneNumber, out var held) && held == phone;

    private static string? NormalizeOptionalEmail(string? email) =>
        string.IsNullOrWhiteSpace(email) ? null : email;

    // Assigns the owning tenant to a platform user that does not yet have one (e.g. a
    // pre-existing account creating its first studio). A user's tenant is set once.
    public void AssignTenant(TenantId tenantId)
    {
        if (TenantId is not null)
            throw new InvalidOperationException("user.tenant_already_assigned");

        TenantId = tenantId;
    }

    // DEC-257 / #7435 — an administrator removed from a space leaves it. Only the space the person actually belongs to is released:
    // clearing the tenant of someone who has since moved elsewhere would revoke the wrong access.
    public void ReleaseTenant(TenantId tenantId)
    {
        if (TenantId != tenantId)
            throw new InvalidOperationException("user.tenant_mismatch");

        TenantId = null;
    }

    // #2666 — an empty ref is not a face, and storing one would render a broken <img> at every avatar in the
    // product. Clearing is its own verb, so the intent is in the call rather than in a sentinel value.
    public void SetAvatar(string avatarRef)
    {
        if (string.IsNullOrWhiteSpace(avatarRef))
            throw new InvalidOperationException("user.avatar_ref_required");

        AvatarRef = avatarRef;
    }

    public void ClearAvatar() => AvatarRef = null;

    // #4521 — remembered as the deauthorize callback removes the login row, so the deletion callback that
    // may follow can still name this person.
    public void RecordFacebookDeauthorization(string providerKey)
    {
        if (string.IsNullOrWhiteSpace(providerKey))
            throw new InvalidOperationException("user.facebook_provider_key_required");

        DeauthorizedFacebookUserId = providerKey;
    }

    // The retention ends with the purpose that justified it.
    public void ClearFacebookDeauthorization() => DeauthorizedFacebookUserId = null;

    // #5423 — a blank reason would be a mark nobody can account for, which is the one shape this field
    // is designed not to have. Same argument as SetAvatar's empty ref: the verb refuses it rather than
    // storing a sentinel.
    public void MarkInternal(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new InvalidOperationException("user.internal_account_reason_required");

        InternalAccountReason = reason;
    }

    // An account can stop being the platform's — a mailbox handed to a real person, say. Clearing is its
    // own verb so the intent is in the call.
    public void ClearInternal() => InternalAccountReason = null;

    // #5976 / DEC-141 — the operator's lock: Identity lockout with no end, the reason and kind on the
    // account, and a rotated security stamp so a cookie or circuit minted before the lock stops validating.
    // Who may lock whom (never yourself, never the last PlatformOwner) needs the operator and a count of
    // owners, neither of which an account can see, so that is the application's check, re-proved where the
    // change is made. What the aggregate refuses is what it alone can know.
    public void LockByOperator(AccountLockKind kind, string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new InvalidOperationException("user.operator_lock_reason_required");
        if (IsOperatorLocked)
            throw new InvalidOperationException("user.already_locked");

        OperatorLockKind = kind;
        OperatorLockReason = reason.Trim();
        LockoutEnabled = true;
        LockoutEnd = LockedIndefinitely;
        RotateSecurityStamp();
    }

    // Also clears the failed-attempt count: an account unlocked with four strikes already on it would be
    // one wrong password from a lockout the operator just lifted.
    public void UnlockByOperator()
    {
        if (!IsOperatorLocked)
            throw new InvalidOperationException("user.not_locked");

        OperatorLockKind = null;
        OperatorLockReason = null;
        LockoutEnd = null;
        AccessFailedCount = 0;
    }

    // DEC-401 — who may create one (a platform admin, never an HTTP endpoint) is the application's and the
    // admin script's check; what the account refuses is what it alone can know: a review account signs in by
    // email + password, so it must HAVE both, and an exemption that is already over is no exemption.
    public void MarkAsReviewAccount(DateTimeOffset now, DateTimeOffset expiresAt)
    {
        if (string.IsNullOrWhiteSpace(Email))
            throw new InvalidOperationException("user.review_account_email_required");
        if (string.IsNullOrEmpty(PasswordHash))
            throw new InvalidOperationException("user.review_account_password_required");
        if (expiresAt <= now)
            throw new InvalidOperationException("user.review_account_expiry_must_be_future");
        if (IsReviewAccount)
            throw new InvalidOperationException("user.already_review_account");

        ReviewAccountExpiresAt = expiresAt;
    }

    // Rotates the stamp for the reason LockByOperator does: a cookie minted while the exemption held carries
    // the claim that lets it past the phone gate, and must stop validating the moment the exemption is gone.
    public void RevokeReviewAccount()
    {
        if (!IsReviewAccount)
            throw new InvalidOperationException("user.not_review_account");

        ReviewAccountExpiresAt = null;
        RotateSecurityStamp();
    }

    // The ONE question the phone gate asks of an account: is the exemption in force NOW. An expired review
    // account is still marked (the audit trail keeps it) but falls back to the normal gate — a lapse errs
    // toward holding, never toward letting through.
    public bool HoldsReviewExemption(DateTimeOffset now) =>
        ReviewAccountExpiresAt is { } expiresAt && now < expiresAt;

    // «Sign out everywhere». The stamp is what every cookie and every circuit is validated against, so
    // changing it is the whole mechanism — whether a live session NOTICES is the host's validation
    // interval, not this method's (DEC-141 §6).
    public void EndAllSessions() => RotateSecurityStamp();

    private void RotateSecurityStamp() => SecurityStamp = Guid.NewGuid().ToString();

    // #4789 — additive-only: no presence requirement, well-formedness is the VO's own job.
    public void SetSocialMediaLink(SocialMediaLink link) => SocialMediaLink = link;

    public void ClearSocialMediaLink() => SocialMediaLink = null;

    // #5619 — the person closed the offer; do not ask again until the given instant. The caller decides
    // the floor (owner ruling: 7 days), not this method — same split as MarkInternal taking a reason
    // rather than inventing one.
    public void DismissPasskeyOffer(DateTimeOffset until) => PasskeyOfferDismissedUntil = until;

    public void MarkWhatsNewViewed(DateTimeOffset at) => WhatsNewViewedAt = at;

    // The first acceptance stays: it is the record of the registration, and a later pass of the same step must not rewrite it.
    public void AcceptPlatformDocuments(int termsVersion, int policyVersion, DateTimeOffset at)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(termsVersion, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(policyVersion, 1);
        if (DocumentsAcceptedAtUtc is not null)
            return;

        AcceptedTermsVersion = termsVersion;
        AcceptedPolicyVersion = policyVersion;
        DocumentsAcceptedAtUtc = at;
    }

    // #5975, action A / DEC-137 §4 — the survivor takes the retired account's email only when it has none
    // of its own; a survivor that already carries an email keeps it, and the retired one is simply dropped
    // (DEC-137 §5's "conflicts refuse, they are not auto-resolved" reasoning extended to this narrower
    // case: the merge never overwrites the survivor's own identity data). Copies the already-normalized
    // value rather than recomputing it, since the source account's own normalization is already correct.
    public void ReceiveMergedEmail(string? email, string? normalizedEmail)
    {
        if (Email is not null || email is null)
            return;

        Email = email;
        NormalizedEmail = normalizedEmail;
    }

    // #5975, action A / DEC-137 §4 — the RETIRED side of a merge: password, security stamp and any
    // recovery codes are dropped (never move to the survivor); the row stays but signs in for nobody ever
    // again. Idempotent (DEC-137 §6: a merge step must be safe to run twice) — retiring an already-retired
    // account is a no-op, not an error, since outbox-driven re-pointing is at-least-once.
    public void RetireForMerge(Guid mergeId)
    {
        if (IsRetiredByMerge)
            return;

        RetiredByMergeId = mergeId;
        DisableAndFreeKeys();
    }

    // #7005 / DEC-137 §9 — the EMPTY phone-keyed duplicate the operator proved empty (no data, no roles)
    // gives up the number so the real, email-keyed account can take it through change-phone. Disabled and
    // key-freed exactly like a merge's retired row, minus a survivor. Idempotent for the same reason.
    public void ReleaseKeys(Guid actionId)
    {
        if (IsKeysReleased || IsRetiredByMerge)
            return;

        KeysReleasedByActionId = actionId;
        DisableAndFreeKeys();
    }

    // DEC-303 (#7556) — the person's account was erased by an executed deletion request. Set once; a row that carries it is a tombstone.
    public DateTimeOffset? DeletedAtUtc { get; private set; }

    public bool IsDeleted => DeletedAtUtc is not null;

    // The account is erased and the history stays: the keys, the e-mail, the password, the face, the links and the first-touch
    // attribution go; the row stays disabled and unreachable so every record that points at its id keeps its shape and is
    // read as «Видалений обліковий запис». Idempotent — the outbox delivers at least once.
    public void EraseForDeletion(DateTimeOffset now)
    {
        if (IsDeleted)
            return;

        DeletedAtUtc = now;
        // #12132 (Tesseract's review) — the tombstone is saved through the store, not UserManager, so nothing else moves the concurrency token:
        // a UserManager.UpdateAsync of the live row loaded before the erasure (an avatar upload mid-deletion) would pass the token check and
        // write that row back over the tombstone, undeleting the account. A new token makes that write fail instead.
        ConcurrencyStamp = Guid.NewGuid().ToString();
        DisableAndFreeKeys();
        AvatarRef = null;
        SocialMediaLink = null;
        DeauthorizedFacebookUserId = null;
        Attribution = null;
        ActiveFacetRole = null;
    }

    // FlowOS#11048, layer 3 — an account of a STAND generation that was archived: it is erased exactly as a deleted account is, then its tombstone name records the generation it ended in, so the weekly purge
    // finds it by that name and an account a person deleted (`released-…`) is never taken for one. Like DisableAndFreeKeys it gives a key up and assigns nobody a new one. Only the stand reset calls it,
    // and only for an account on a stand domain (StandScope).
    public void EraseForStandArchive(DateTimeOffset now, string generation)
    {
        EraseForDeletion(now);
        UserName = $"old-{generation}-{Id:N}";
        NormalizedUserName = UserName.ToUpperInvariant();
    }

    private void DisableAndFreeKeys()
    {
        Email = null;
        NormalizedEmail = null;
        // The key is a unique index on NormalizedUserName and UserName is non-null, so "free" means a
        // tombstone nobody can type or sign in with, not null. The id keeps it unique per row.
        UserName = $"released-{Id:N}";
        NormalizedUserName = UserName.ToUpperInvariant();
        PhoneNumber = null;
        PhoneNumberConfirmed = false;
        PasswordHash = null;
        LockoutEnabled = true;
        LockoutEnd = LockedIndefinitely;
        RotateSecurityStamp();
    }
}
