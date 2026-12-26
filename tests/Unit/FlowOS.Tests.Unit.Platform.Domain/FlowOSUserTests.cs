using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

public sealed class FlowOSUserTests
{
    private static readonly AccountPhoneKey Key = AccountPhoneKey.Create("+380501234567");

    [Fact]
    public void CreatePlatformUser_WithNoAttribution_LeavesAttributionNull()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "owner@example.com");

        Assert.Null(user.Attribution);
    }

    [Fact]
    public void CreatePlatformUser_WithAttribution_AttachesItToTheUser()
    {
        var attribution = AttributionInfo.Capture("newsletter", "email", "spring-sale", null, null, null);

        var user = FlowOSUser.CreatePlatformUser(Key, "owner@example.com", attribution);

        Assert.Equal(attribution, user.Attribution);
    }

    [Fact]
    public void AssignTenant_SetsTenant_WhenUserHasNone()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "owner@example.com");
        var tenantId = TenantId.New();

        user.AssignTenant(tenantId);

        Assert.Equal(tenantId, user.TenantId);
    }

    [Fact]
    public void AssignTenant_Throws_WhenUserAlreadyHasTenant()
    {
        var user = FlowOSUser.CreateTenantUser(Key, TenantId.New(), "owner@example.com");

        var ex = Assert.Throws<InvalidOperationException>(() => user.AssignTenant(TenantId.New()));
        Assert.Equal("user.tenant_already_assigned", ex.Message);
    }

    // D52-N1 / #9332 — nothing stores a facet any more (the column is kept for production data only), so a new user carries none.
    [Fact]
    public void NewUser_WearsNoFacetYet()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "nina@example.com");

        Assert.Null(user.ActiveFacetRole);
    }

    // #2681 — these three moved here from PractitionerProfileTests, where they guarded an avatar hanging off
    // the ROLE. The face is the person's, so its guards are the person's; the assertions are the same ones,
    // asked of the aggregate that now owns the answer.
    [Fact]
    public void SetAvatar_SetsReference()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "olena@example.com");

        user.SetAvatar("p.actor.image");

        Assert.Equal("p.actor.image", user.AvatarRef);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void SetAvatar_EmptyRef_Throws(string empty)
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "olena@example.com");

        var ex = Assert.Throws<InvalidOperationException>(() => user.SetAvatar(empty));

        Assert.Equal("user.avatar_ref_required", ex.Message);
        Assert.Null(user.AvatarRef);
    }

    [Fact]
    public void ClearAvatar_RemovesReference()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "olena@example.com");
        user.SetAvatar("p.actor.image");

        user.ClearAvatar();

        Assert.Null(user.AvatarRef);
    }

    // #4789 — additive-only, unverified. No presence requirement anywhere: a new user starts with none.
    [Fact]
    public void NewUser_HasNoSocialMediaLink()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "olena@example.com");

        Assert.Null(user.SocialMediaLink);
    }

    [Fact]
    public void SetSocialMediaLink_SetsTheLink()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "olena@example.com");
        Assert.True(SocialMediaLink.TryCreate("https://instagram.com/olena", out var link));

        user.SetSocialMediaLink(link);

        Assert.Equal(link, user.SocialMediaLink);
    }

    [Fact]
    public void ClearSocialMediaLink_RemovesTheLink()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "olena@example.com");
        Assert.True(SocialMediaLink.TryCreate("https://instagram.com/olena", out var link));
        user.SetSocialMediaLink(link);

        user.ClearSocialMediaLink();

        Assert.Null(user.SocialMediaLink);
    }

    // #5135 — the key IS the phone: UserName carries it, which is what makes Identity's existing unique
    // index on NormalizedUserName enforce the account key without a second index of our own.
    [Fact]
    public void CreatePlatformUser_PutsTheCanonicalPhoneInUserNameAndPhoneNumber()
    {
        var user = FlowOSUser.CreatePlatformUser(Key);

        Assert.Equal("+380501234567", user.UserName);
        Assert.Equal("+380501234567", user.PhoneNumber);
    }

    // The email is optional now, and its absence must be NULL rather than an empty string: '' is an
    // ordinary value in a unique index and would let exactly one email-less account exist, while NULLs
    // do not collide. The filtered unique index in PlatformDbContext depends on this.
    [Fact]
    public void CreatePlatformUser_WithNoEmail_LeavesEmailNullRatherThanEmpty()
    {
        var user = FlowOSUser.CreatePlatformUser(Key);

        Assert.Null(user.Email);
    }

    [Fact]
    public void CreateTenantUser_PutsTheCanonicalPhoneInUserName_AndKeepsTheTenant()
    {
        var tenantId = TenantId.New();

        var user = FlowOSUser.CreateTenantUser(Key, tenantId);

        Assert.Equal("+380501234567", user.UserName);
        Assert.Equal(tenantId, user.TenantId);
        Assert.Null(user.Email);
    }

    // Control on the type, not on this class: the factory takes an AccountPhoneKey, so an account with a
    // non-canonical number cannot be constructed at all. Two spellings of one number are one key, and
    // therefore one UserName — which is the whole reason the key is not a string here.
    [Fact]
    public void TwoSpellingsOfOneNumber_ProduceOneUserName()
    {
        var typed = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380 50 123-4567"));
        var fromTelegram = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("380501234567"));

        Assert.Equal(typed.UserName, fromTelegram.UserName);
    }

    // Zenbook's finding on #5152, from real PostgreSQL. The filtered unique index excludes NULL only, so
    // an empty string is an ordinary value in it and two accounts carrying "" collide — while the FIRST
    // one passes, which is what makes this invisible on a stand holding a single test account. A caller
    // with no email to give (the Telegram door has none at all) must not be able to produce that value.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void CreatePlatformUser_WithAnAbsentEmail_StoresNullRatherThanAnEmptyString(string? email)
    {
        var user = FlowOSUser.CreatePlatformUser(Key, email);

        Assert.Null(user.Email);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void CreateTenantUser_WithAnAbsentEmail_StoresNullRatherThanAnEmptyString(string? email)
    {
        var user = FlowOSUser.CreateTenantUser(Key, TenantId.New(), email);

        Assert.Null(user.Email);
    }

    // Control, so the two theories above cannot pass by the factory simply dropping every email.
    [Fact]
    public void CreatePlatformUser_WithARealEmail_KeepsIt()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "nina@example.com");

        Assert.Equal("nina@example.com", user.Email);
    }

    // #5423 — the marker that says an account is not a person.

    [Fact]
    public void NewUser_IsNotInternal()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "someone@example.com");

        Assert.Null(user.InternalAccountReason);
        Assert.False(user.IsInternal);
    }

    [Fact]
    public void MarkInternal_RecordsTheReasonAndMarksTheAccount()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "browser-tests@flowos.in.ua");

        user.MarkInternal("E2E browser harness");

        Assert.Equal("E2E browser harness", user.InternalAccountReason);
        Assert.True(user.IsInternal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void MarkInternal_WithoutAReason_Throws(string blank)
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "browser-tests@flowos.in.ua");

        var ex = Assert.Throws<InvalidOperationException>(() => user.MarkInternal(blank));

        Assert.Equal("user.internal_account_reason_required", ex.Message);
        Assert.False(user.IsInternal);
    }

    [Fact]
    public void ClearInternal_ReturnsTheAccountToBeingSomeones()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "contacts@flowos.in.ua");
        user.MarkInternal("public contact mailbox");

        user.ClearInternal();

        Assert.Null(user.InternalAccountReason);
        Assert.False(user.IsInternal);
    }

    // #5976 / DEC-141 — the operator's lock, the unlock, and «sign out everywhere».

    [Fact]
    public void NewUser_IsNotOperatorLocked()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "someone@example.com");

        Assert.False(user.IsOperatorLocked);
        Assert.Null(user.OperatorLockKind);
        Assert.Null(user.OperatorLockReason);
    }

    [Theory]
    [InlineData(AccountLockKind.Violation)]
    [InlineData(AccountLockKind.Compromise)]
    public void LockByOperator_RecordsKindAndReasonAndDeniesSignInWithNoEnd(AccountLockKind kind)
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "someone@example.com");

        user.LockByOperator(kind, "  spam sent in the studio's name  ");

        Assert.True(user.IsOperatorLocked);
        Assert.Equal(kind, user.OperatorLockKind);
        Assert.Equal("spam sent in the studio's name", user.OperatorLockReason);
        Assert.True(user.LockoutEnabled);
        Assert.True(user.LockoutEnd > DateTimeOffset.UtcNow.AddYears(1000));
    }

    [Fact]
    public void LockByOperator_RotatesTheSecurityStampSoLiveSessionsStopValidating()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "someone@example.com");
        user.EndAllSessions();
        var before = user.SecurityStamp;

        user.LockByOperator(AccountLockKind.Violation, "spam sent in the studio's name");

        Assert.NotNull(user.SecurityStamp);
        Assert.NotEqual(before, user.SecurityStamp);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void LockByOperator_WithoutAReason_ThrowsAndLocksNothing(string blank)
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "someone@example.com");

        var ex = Assert.Throws<InvalidOperationException>(
            () => user.LockByOperator(AccountLockKind.Violation, blank));

        Assert.Equal("user.operator_lock_reason_required", ex.Message);
        Assert.False(user.IsOperatorLocked);
        Assert.Null(user.LockoutEnd);
        Assert.Null(user.SecurityStamp);
    }

    [Fact]
    public void LockByOperator_OnAnAlreadyLockedAccount_ThrowsAndKeepsTheFirstLock()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "someone@example.com");
        user.LockByOperator(AccountLockKind.Compromise, "logins from two countries");

        var ex = Assert.Throws<InvalidOperationException>(
            () => user.LockByOperator(AccountLockKind.Violation, "a different reason entirely"));

        Assert.Equal("user.already_locked", ex.Message);
        Assert.Equal(AccountLockKind.Compromise, user.OperatorLockKind);
        Assert.Equal("logins from two countries", user.OperatorLockReason);
    }

    [Fact]
    public void UnlockByOperator_LiftsTheLockAndResetsTheFailedAttempts()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "someone@example.com");
        user.LockByOperator(AccountLockKind.Violation, "spam sent in the studio's name");
        user.AccessFailedCount = 4;

        user.UnlockByOperator();

        Assert.False(user.IsOperatorLocked);
        Assert.Null(user.OperatorLockKind);
        Assert.Null(user.OperatorLockReason);
        Assert.Null(user.LockoutEnd);
        Assert.Equal(0, user.AccessFailedCount);
    }

    [Fact]
    public void UnlockByOperator_OnAnAccountThatIsNotLocked_Throws()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "someone@example.com");

        var ex = Assert.Throws<InvalidOperationException>(() => user.UnlockByOperator());

        Assert.Equal("user.not_locked", ex.Message);
    }

    // Identity's own brute-force lockout sets an END and nothing else. It must not read as an operator's
    // lock, because the sign-in door tells them apart by these fields and the two messages differ.
    [Fact]
    public void AnIdentityLockout_IsNotAnOperatorLock()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "someone@example.com");

        user.LockoutEnabled = true;
        user.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(15);

        Assert.False(user.IsOperatorLocked);
    }

    [Fact]
    public void EndAllSessions_ChangesTheSecurityStampEveryTime()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "someone@example.com");

        user.EndAllSessions();
        var first = user.SecurityStamp;
        user.EndAllSessions();

        Assert.NotNull(first);
        Assert.NotEqual(first, user.SecurityStamp);
    }

    // The account this whole design exists to NOT catch: a real person whose address sits on the same
    // domain as the service accounts. Nothing about the address may mark them.
    [Fact]
    public void AnAccountOnTheServiceDomain_IsNotInternalByVirtueOfItsAddress()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "syntez@flowos.in.ua");

        Assert.False(user.IsInternal);
    }

    // #5619 — the passkey offer's dismissal floor.

    [Fact]
    public void NewUser_HasNoPasskeyOfferDismissal()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "nina@example.com");

        Assert.Null(user.PasskeyOfferDismissedUntil);
    }

    [Fact]
    public void DismissPasskeyOffer_RecordsTheGivenInstant()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "nina@example.com");
        var until = new DateTimeOffset(2026, 9, 21, 0, 0, 0, TimeSpan.Zero);

        user.DismissPasskeyOffer(until);

        Assert.Equal(until, user.PasskeyOfferDismissedUntil);
    }

    // The caller decides the floor (owner ruling: 7 days) — this only proves the domain stores whatever
    // instant it is handed, and a later dismissal overwrites an earlier one rather than accumulating.
    [Fact]
    public void DismissPasskeyOffer_CalledAgain_OverwritesThePreviousFloor()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "nina@example.com");
        user.DismissPasskeyOffer(new DateTimeOffset(2026, 9, 21, 0, 0, 0, TimeSpan.Zero));
        var later = new DateTimeOffset(2026, 10, 5, 0, 0, 0, TimeSpan.Zero);

        user.DismissPasskeyOffer(later);

        Assert.Equal(later, user.PasskeyOfferDismissedUntil);
    }

    // #5975, action A / DEC-137 §4.
    [Fact]
    public void ReceiveMergedEmail_SetsEmail_WhenSurvivorHasNone()
    {
        var user = FlowOSUser.CreatePlatformUser(Key);

        user.ReceiveMergedEmail("retired@example.com", "RETIRED@EXAMPLE.COM");

        Assert.Equal("retired@example.com", user.Email);
        Assert.Equal("RETIRED@EXAMPLE.COM", user.NormalizedEmail);
    }

    // DEC-137 §4: the survivor's own email is never overwritten — the retired one is simply dropped.
    [Fact]
    public void ReceiveMergedEmail_DoesNothing_WhenSurvivorAlreadyHasAnEmail()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "survivor@example.com");

        user.ReceiveMergedEmail("retired@example.com", "RETIRED@EXAMPLE.COM");

        Assert.Equal("survivor@example.com", user.Email);
    }

    [Fact]
    public void ReceiveMergedEmail_DoesNothing_WhenSourceEmailIsNull()
    {
        var user = FlowOSUser.CreatePlatformUser(Key);

        user.ReceiveMergedEmail(null, null);

        Assert.Null(user.Email);
    }

    [Fact]
    public void RetireForMerge_ClearsEmailAndPassword_AndLocksTheAccountIndefinitely()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "retired@example.com");
        var mergeId = Guid.NewGuid();

        user.RetireForMerge(mergeId);

        Assert.Equal(mergeId, user.RetiredByMergeId);
        Assert.True(user.IsRetiredByMerge);
        Assert.Null(user.Email);
        Assert.Null(user.NormalizedEmail);
        Assert.Null(user.PasswordHash);
        Assert.True(user.LockoutEnabled);
        Assert.NotNull(user.LockoutEnd);
        Assert.True(user.LockoutEnd > DateTimeOffset.UtcNow.AddYears(100));
    }

    // DEC-137 §6 — a merge step must be safe to run twice: re-retiring an already-retired account keeps
    // the original merge id rather than being overwritten by a second, unrelated merge attempt.
    [Fact]
    public void RetireForMerge_IsIdempotent_KeepsTheOriginalMergeId()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "retired@example.com");
        var firstMergeId = Guid.NewGuid();
        user.RetireForMerge(firstMergeId);

        user.RetireForMerge(Guid.NewGuid());

        Assert.Equal(firstMergeId, user.RetiredByMergeId);
    }

    // #7005 / DEC-137 §4a — a retired row gives up the number, so change-phone can hand it to someone else.
    [Fact]
    public void RetireForMerge_FreesTheAccountKeys()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "retired@example.com");

        user.RetireForMerge(Guid.NewGuid());

        Assert.NotEqual(Key.Value, user.UserName);
        Assert.Equal(user.UserName!.ToUpperInvariant(), user.NormalizedUserName);
        Assert.Null(user.PhoneNumber);
        Assert.False(user.PhoneNumberConfirmed);
    }

    [Fact]
    public void ReleaseKeys_FreesTheKeys_AndTombstonesAreUniquePerRow()
    {
        var first = FlowOSUser.CreatePlatformUser(Key);
        var second = FlowOSUser.CreatePlatformUser(Key);

        first.ReleaseKeys(Guid.NewGuid());
        second.ReleaseKeys(Guid.NewGuid());

        Assert.True(first.IsKeysReleased);
        Assert.False(first.IsRetiredByMerge);
        Assert.Null(first.PhoneNumber);
        Assert.NotEqual(first.NormalizedUserName, second.NormalizedUserName);
    }

    [Fact]
    public void NewUser_HasNoWhatsNewBaseline() =>
        Assert.Null(FlowOSUser.CreatePlatformUser(Key, "nina@example.com").WhatsNewViewedAt);

    [Fact]
    public void MarkWhatsNewViewed_RecordsTheInstant_AndALaterViewOverwritesIt()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "nina@example.com");
        user.MarkWhatsNewViewed(new DateTimeOffset(2026, 10, 20, 9, 0, 0, TimeSpan.Zero));
        var later = new DateTimeOffset(2026, 10, 27, 9, 0, 0, TimeSpan.Zero);

        user.MarkWhatsNewViewed(later);

        Assert.Equal(later, user.WhatsNewViewedAt);
    }

    private static readonly DateTimeOffset Now = new(2026, 11, 12, 12, 0, 0, TimeSpan.Zero);

    private static FlowOSUser AccountWithPassword(string? email = "reviewer@example.com")
    {
        var user = FlowOSUser.CreatePlatformUser(Key, email);
        user.PasswordHash = "hashed-password";
        return user;
    }

    [Fact]
    public void MarkAsReviewAccount_RecordsTheExpiry_AndTheAccountIsAReviewAccount()
    {
        var user = AccountWithPassword();

        user.MarkAsReviewAccount(Now, Now.AddDays(30));

        Assert.True(user.IsReviewAccount);
        Assert.Equal(Now.AddDays(30), user.ReviewAccountExpiresAt);
    }

    [Fact]
    public void AFreshAccount_IsNotAReviewAccount_AndHoldsNoExemption()
    {
        var user = AccountWithPassword();

        Assert.False(user.IsReviewAccount);
        Assert.False(user.HoldsReviewExemption(Now));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void MarkAsReviewAccount_WithoutAnEmail_Throws(string? email)
    {
        var user = AccountWithPassword(email);

        var ex = Assert.Throws<InvalidOperationException>(() => user.MarkAsReviewAccount(Now, Now.AddDays(30)));

        Assert.Equal("user.review_account_email_required", ex.Message);
        Assert.False(user.IsReviewAccount);
    }

    [Fact]
    public void MarkAsReviewAccount_WithoutAPassword_Throws()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "reviewer@example.com");

        var ex = Assert.Throws<InvalidOperationException>(() => user.MarkAsReviewAccount(Now, Now.AddDays(30)));

        Assert.Equal("user.review_account_password_required", ex.Message);
        Assert.False(user.IsReviewAccount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void MarkAsReviewAccount_WithAnExpiryThatIsNotInTheFuture_Throws(int daysFromNow)
    {
        var user = AccountWithPassword();

        var ex = Assert.Throws<InvalidOperationException>(
            () => user.MarkAsReviewAccount(Now, Now.AddDays(daysFromNow)));

        Assert.Equal("user.review_account_expiry_must_be_future", ex.Message);
        Assert.False(user.IsReviewAccount);
    }

    [Fact]
    public void MarkAsReviewAccount_OnAnAccountThatAlreadyIsOne_Throws_AndKeepsTheFirstExpiry()
    {
        var user = AccountWithPassword();
        user.MarkAsReviewAccount(Now, Now.AddDays(30));

        var ex = Assert.Throws<InvalidOperationException>(() => user.MarkAsReviewAccount(Now, Now.AddDays(90)));

        Assert.Equal("user.already_review_account", ex.Message);
        Assert.Equal(Now.AddDays(30), user.ReviewAccountExpiresAt);
    }

    [Fact]
    public void HoldsReviewExemption_IsTrueBeforeTheExpiry_AndFalseAtAndAfterIt()
    {
        var user = AccountWithPassword();
        var expiry = Now.AddDays(30);
        user.MarkAsReviewAccount(Now, expiry);

        Assert.True(user.HoldsReviewExemption(Now));
        Assert.True(user.HoldsReviewExemption(expiry.AddTicks(-1)));
        Assert.False(user.HoldsReviewExemption(expiry));
        Assert.False(user.HoldsReviewExemption(expiry.AddDays(1)));
    }

    [Fact]
    public void AnExpiredReviewAccount_StaysMarkedForTheAuditTrail_ButHoldsNoExemption()
    {
        var user = AccountWithPassword();
        user.MarkAsReviewAccount(Now, Now.AddDays(30));
        var afterExpiry = Now.AddDays(31);

        Assert.True(user.IsReviewAccount);
        Assert.False(user.HoldsReviewExemption(afterExpiry));
    }

    [Fact]
    public void RevokeReviewAccount_ClearsTheStatus_AndTheExemptionWithIt()
    {
        var user = AccountWithPassword();
        user.MarkAsReviewAccount(Now, Now.AddDays(30));

        user.RevokeReviewAccount();

        Assert.False(user.IsReviewAccount);
        Assert.Null(user.ReviewAccountExpiresAt);
        Assert.False(user.HoldsReviewExemption(Now));
    }

    [Fact]
    public void RevokeReviewAccount_RotatesTheSecurityStampSoACookieMintedWithTheExemptionStopsValidating()
    {
        var user = AccountWithPassword();
        user.MarkAsReviewAccount(Now, Now.AddDays(30));
        user.EndAllSessions();
        var before = user.SecurityStamp;

        user.RevokeReviewAccount();

        Assert.NotNull(user.SecurityStamp);
        Assert.NotEqual(before, user.SecurityStamp);
    }

    [Fact]
    public void RevokeReviewAccount_OnAnAccountThatIsNotOne_Throws()
    {
        var user = AccountWithPassword();

        var ex = Assert.Throws<InvalidOperationException>(() => user.RevokeReviewAccount());

        Assert.Equal("user.not_review_account", ex.Message);
    }

    [Fact]
    public void ARevokedReviewAccount_CanBeMarkedAgain()
    {
        var user = AccountWithPassword();
        user.MarkAsReviewAccount(Now, Now.AddDays(30));
        user.RevokeReviewAccount();

        user.MarkAsReviewAccount(Now, Now.AddDays(10));

        Assert.Equal(Now.AddDays(10), user.ReviewAccountExpiresAt);
    }

    [Fact]
    public void CreateReviewAccount_IsKeyedByItsEmail_HasNoPhone_AndIsNotYetMarked()
    {
        var user = FlowOSUser.CreateReviewAccount("  reviewer@example.com ");

        Assert.Equal("reviewer@example.com", user.Email);
        Assert.Equal("reviewer@example.com", user.UserName);
        Assert.Null(user.PhoneNumber);
        Assert.False(user.PhoneNumberConfirmed);
        Assert.False(user.IsReviewAccount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void CreateReviewAccount_WithoutAnEmail_Throws(string email)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => FlowOSUser.CreateReviewAccount(email));

        Assert.Equal("user.review_account_email_required", ex.Message);
    }

    [Fact]
    public void ACreatedReviewAccount_CannotBeMarkedUntilItHasAPassword_SoNoPhonelessOrdinaryAccountCanExist()
    {
        var user = FlowOSUser.CreateReviewAccount("reviewer@example.com");

        var ex = Assert.Throws<InvalidOperationException>(() => user.MarkAsReviewAccount(Now, Now.AddDays(30)));

        Assert.Equal("user.review_account_password_required", ex.Message);
    }

    // DEC-432 — the two new key kinds, fixed at birth.
    [Fact]
    public void CreateEmailKeyedUser_IsKeyedByItsConfirmedAddress_WithNoPhone()
    {
        var user = FlowOSUser.CreateEmailKeyedUser("  anna@example.com ");

        Assert.Equal("anna@example.com", user.UserName);
        Assert.Equal("anna@example.com", user.Email);
        Assert.True(user.EmailConfirmed);
        Assert.Null(user.PhoneNumber);
        Assert.False(user.PhoneNumberConfirmed);
        Assert.Equal(AccountKeyKind.Email, user.KeyKind);
        Assert.True(user.HoldsConfirmedKey);
    }

    [Fact]
    public void CreateTelegramKeyedUser_IsKeyedByItsTelegramId_WithNoPhoneOrAddress()
    {
        var user = FlowOSUser.CreateTelegramKeyedUser(4242);

        Assert.Equal("tg-4242", user.UserName);
        Assert.Null(user.Email);
        Assert.Null(user.PhoneNumber);
        Assert.Equal(AccountKeyKind.Telegram, user.KeyKind);
        Assert.True(user.HoldsConfirmedKey);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-an-address")]
    public void CreateEmailKeyedUser_WithoutAnAddress_Throws(string email)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => FlowOSUser.CreateEmailKeyedUser(email));

        Assert.Equal("user.email_key_invalid", ex.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void CreateTelegramKeyedUser_WithoutAPositiveId_Throws(long id)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => FlowOSUser.CreateTelegramKeyedUser(id));

        Assert.Equal("user.telegram_key_invalid", ex.Message);
    }

    [Fact]
    public void APhoneKeyedAccount_HoldsAConfirmedKey_OnlyOnceItsPhoneIsConfirmed()
    {
        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380501234567"));

        Assert.Equal(AccountKeyKind.Phone, user.KeyKind);
        Assert.False(user.HoldsConfirmedKey);

        user.PhoneNumberConfirmed = true;

        Assert.True(user.HoldsConfirmedKey);
    }

    [Fact]
    public void AnEmailKey_IsNotConfirmed_WhenTheAddressIsUnconfirmedOrDiffersFromTheKey()
    {
        var unconfirmed = FlowOSUser.CreateEmailKeyedUser("anna@example.com");
        unconfirmed.EmailConfirmed = false;
        var moved = FlowOSUser.CreateEmailKeyedUser("anna@example.com");
        moved.Email = "other@example.com";

        Assert.False(unconfirmed.HoldsConfirmedKey);
        Assert.False(moved.HoldsConfirmedKey);
    }

    [Fact]
    public void AReviewAccount_NeverHoldsAConfirmedKey()
    {
        var user = FlowOSUser.CreateReviewAccount("reviewer@example.com");
        user.EmailConfirmed = true;
        user.PasswordHash = "hashed-password";
        user.MarkAsReviewAccount(new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero));

        Assert.Equal(AccountKeyKind.Email, user.KeyKind);
        Assert.False(user.HoldsConfirmedKey);
    }

    // Review of #12171 — an address that starts with the Telegram prefix is still an e-mail key: before the fix it read as Telegram and held its
    // key unconfirmed (and past a review account's window).
    [Theory]
    [InlineData("tg-anna@company.com")]
    [InlineData("tg-123@company.com")]
    public void AnAddressStartingWithTheTelegramPrefix_IsAnEmailKey_AndDoesNotHoldItUnconfirmed(string address)
    {
        var user = FlowOSUser.CreateEmailKeyedUser(address);
        user.EmailConfirmed = false;

        Assert.Equal(AccountKeyKind.Email, user.KeyKind);
        Assert.Null(user.TelegramKeyId);
        Assert.False(user.HoldsConfirmedKey);
    }

    [Fact]
    public void AReviewAccountWhoseAddressStartsWithTheTelegramPrefix_NeverHoldsAConfirmedKey()
    {
        var user = FlowOSUser.CreateReviewAccount("tg-reviewer@example.com");
        user.EmailConfirmed = true;
        user.PasswordHash = "hashed-password";
        user.MarkAsReviewAccount(new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero));

        Assert.Equal(AccountKeyKind.Email, user.KeyKind);
        Assert.False(user.HoldsConfirmedKey);
    }

    [Fact]
    public void ATelegramKey_NamesItsTelegramId()
    {
        Assert.Equal(4242, FlowOSUser.CreateTelegramKeyedUser(4242).TelegramKeyId);
        Assert.Null(FlowOSUser.CreateEmailKeyedUser("anna@example.com").TelegramKeyId);
    }

    // #13571 — the acceptance of the registration is kept; a second pass of the name step does not rewrite it.
    [Fact]
    public void AcceptPlatformDocuments_KeepsTheFirstAcceptance()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "nina@example.com");
        var at = new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);

        user.AcceptPlatformDocuments(3, 2, at);
        user.AcceptPlatformDocuments(4, 4, at.AddDays(1));

        Assert.Equal((3, 2, at), (user.AcceptedTermsVersion, user.AcceptedPolicyVersion, user.DocumentsAcceptedAtUtc));
    }

}
