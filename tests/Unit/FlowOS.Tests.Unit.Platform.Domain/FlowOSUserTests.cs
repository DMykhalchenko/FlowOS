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

    // #2583 — the chosen facet belongs to the person, so it outlives the circuit that chose it.
    [Fact]
    public void NewUser_WearsNoFacetYet()
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "nina@example.com");

        Assert.Null(user.ActiveFacetRole);
    }

    [Theory]
    [InlineData(FlowOSRoles.Student)]
    [InlineData(FlowOSRoles.Teacher)]
    [InlineData(FlowOSRoles.Host)]
    public void SetActiveFacet_RemembersTheFacetChosen(string facet)
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "nina@example.com");

        user.SetActiveFacet(facet);

        Assert.Equal(facet, user.ActiveFacetRole);
    }

    // A platform role is authorisation, not a hat. There is no PlatformAdmin shell to render, and a
    // stored one would ask the switcher for a facet that does not exist.
    [Theory]
    [InlineData(FlowOSRoles.PlatformAdmin)]
    [InlineData("NotARole")]
    public void SetActiveFacet_RefusesAnythingThatIsNotAFacet(string notAFacet)
    {
        var user = FlowOSUser.CreatePlatformUser(Key, "nina@example.com");

        var ex = Assert.Throws<InvalidOperationException>(() => user.SetActiveFacet(notAFacet));

        Assert.Equal("user.invalid_facet", ex.Message);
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
}
