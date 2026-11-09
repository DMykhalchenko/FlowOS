using System.Linq;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

public sealed class TenantTests
{
    private static readonly TenantId Id = TenantId.New();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public void Suspend_ActiveTenant_RaisesTenantSuspended()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        tenant.Suspend("admin@flowos.app", "policy violation", Now);

        Assert.Equal(TenantStatus.Suspended, tenant.Status);
        Assert.Single(tenant.DomainEvents.OfType<TenantSuspended>());
    }

    [Fact]
    public void Suspend_WithoutDisplayReason_LeavesItNotSpecified()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        tenant.Suspend("admin@flowos.app", "operator-only text", Now);

        Assert.Equal(SuspensionDisplayReason.NotSpecified, tenant.SuspensionDisplayReason);
    }

    [Fact]
    public void Suspend_WithDisplayReason_StoresTheValueAndNotTheOperatorText()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        tenant.Suspend("admin@flowos.app", "operator-only text", Now, SuspensionDisplayReason.TariffUnpaid);

        Assert.Equal(SuspensionDisplayReason.TariffUnpaid, tenant.SuspensionDisplayReason);
        Assert.DoesNotContain("operator-only", tenant.SuspensionDisplayReason.ToString());
    }

    [Fact]
    public void Suspend_UndefinedDisplayReason_IsRefused()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        var ex = Assert.Throws<InvalidOperationException>(() =>
            tenant.Suspend("admin@flowos.app", "a valid reason", Now, (SuspensionDisplayReason)99));

        Assert.Equal("tenant.display_reason_invalid", ex.Message);
        Assert.Equal(TenantStatus.Active, tenant.Status);
    }

    [Fact]
    public void Activate_ClearsTheDisplayReason()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.Suspend("admin@flowos.app", "a valid reason", Now, SuspensionDisplayReason.TariffUnpaid);

        tenant.Activate("admin@flowos.app", Now);

        Assert.Equal(SuspensionDisplayReason.NotSpecified, tenant.SuspensionDisplayReason);
    }

    [Fact]
    public void Suspend_IsIdempotent()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.Suspend("admin@flowos.app", "a valid reason", Now);

        tenant.Suspend("admin@flowos.app", "second reason", Now);

        Assert.Single(tenant.DomainEvents.OfType<TenantSuspended>());
    }

    [Fact]
    public void Activate_SuspendedTenant_RaisesTenantActivated()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.Suspend("admin@flowos.app", "a valid reason", Now);

        tenant.Activate("admin@flowos.app", Now);

        Assert.Equal(TenantStatus.Active, tenant.Status);
        Assert.Single(tenant.DomainEvents.OfType<TenantActivated>());
    }

    [Fact]
    public void Activate_IsIdempotent()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        tenant.Activate("admin@flowos.app", Now);

        Assert.Empty(tenant.DomainEvents.OfType<TenantActivated>());
        Assert.Equal(TenantStatus.Active, tenant.Status);
    }

    [Fact]
    public void Deactivate_SuspendedTenant_RaisesTenantDeactivated()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.Suspend("admin@flowos.app", "a valid reason", Now);

        tenant.Deactivate("admin@flowos.app", "permanently closed", Now);

        Assert.Equal(TenantStatus.Deactivated, tenant.Status);
        Assert.Single(tenant.DomainEvents.OfType<TenantDeactivated>());
    }

    [Fact]
    public void Suspend_DeactivatedTenant_Throws()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.Deactivate("admin@flowos.app", "a valid reason", Now);

        var ex = Assert.Throws<InvalidOperationException>(() => tenant.Suspend("admin@flowos.app", "another reason", Now));
        Assert.Equal("tenant.already_deactivated", ex.Message);
    }

    [Fact]
    public void Activate_DeactivatedTenant_Throws()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.Deactivate("admin@flowos.app", "a valid reason", Now);

        var ex = Assert.Throws<InvalidOperationException>(() => tenant.Activate("admin@flowos.app", Now));
        Assert.Equal("tenant.already_deactivated", ex.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("too short")]
    [InlineData("  padded  ")]
    public void Suspend_WithoutARealReason_IsRefusedAndChangesNothing(string reason)
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        var ex = Assert.Throws<InvalidOperationException>(() => tenant.Suspend("admin@flowos.app", reason, Now));

        Assert.Equal("tenant.reason_required", ex.Message);
        Assert.Equal(TenantStatus.Active, tenant.Status);
        Assert.Empty(tenant.DomainEvents.OfType<TenantSuspended>());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("too short")]
    public void Deactivate_WithoutARealReason_IsRefusedAndChangesNothing(string reason)
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        var ex = Assert.Throws<InvalidOperationException>(() => tenant.Deactivate("admin@flowos.app", reason, Now));

        Assert.Equal("tenant.reason_required", ex.Message);
        Assert.Equal(TenantStatus.Active, tenant.Status);
        Assert.Empty(tenant.DomainEvents.OfType<TenantDeactivated>());
    }

    [Fact]
    public void Suspend_ReasonOfExactlyTheMinimumLength_IsAccepted()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        tenant.Suspend("admin@flowos.app", new string('x', Tenant.MinReasonLength), Now);

        Assert.Equal(TenantStatus.Suspended, tenant.Status);
    }

    [Fact]
    public void Suspend_AlreadySuspended_IsStillANoOp_WhateverTheReason()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.Suspend("admin@flowos.app", "a valid reason", Now);
        var events = tenant.DomainEvents.Count;

        // The reason rule applies to a change that will be made; a repeat changes nothing and stays silent.
        tenant.Suspend("admin@flowos.app", "no", Now);

        Assert.Equal(events, tenant.DomainEvents.Count);
    }

    [Fact]
    public void Suspend_DeactivatedTenantWithAShortReason_SaysDeactivated_NotReasonRequired()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.Deactivate("admin@flowos.app", "a valid reason", Now);

        var ex = Assert.Throws<InvalidOperationException>(() => tenant.Suspend("admin@flowos.app", "no", Now));

        Assert.Equal("tenant.already_deactivated", ex.Message);
    }

    [Fact]
    public void UpdateStudioSettings_ValidGbpUrl_PersistsAndRaisesEvent()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        tenant.UpdateStudioSettings(
            "owner@studio.com",
            "123 Main St",
            "New York",
            "+1 555 000 0000",
            "https://maps.google.com/?cid=12345",
            Tenant.DefaultTimeZoneId,
            null,
            Now);

        Assert.Equal("123 Main St", tenant.StreetAddress);
        Assert.Equal("New York", tenant.AddressLocality);
        // Telephone is now normalized through the PhoneNumber VO (separators stripped).
        Assert.Equal("+15550000000", tenant.Telephone);
        Assert.Equal("https://maps.google.com/?cid=12345", tenant.GoogleBusinessProfileUrl);
        Assert.Single(tenant.DomainEvents.OfType<StudioSettingsUpdated>());
    }

    // D52-P8 (#7444) — «Уточнення» of the address: floor, yard, entrance, after the street on every public line that names the address.
    [Fact]
    public void SetAddressNote_StoresTheTrimmedNote_AndRaisesTheSettingsEvent()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        tenant.SetAddressNote("owner@studio.com", "  2 поверх  ", Now);

        Assert.Equal("2 поверх", tenant.AddressNote);
        Assert.Single(tenant.DomainEvents.OfType<StudioSettingsUpdated>());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void SetAddressNote_Blank_ClearsTheNote(string? blank)
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.SetAddressNote("owner@studio.com", "2 поверх", Now);

        tenant.SetAddressNote("owner@studio.com", blank, Now);

        Assert.Null(tenant.AddressNote);
    }

    [Fact]
    public void SetAddressNote_AtTheLimit_IsAccepted_AndOneOverIsRefused()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        tenant.SetAddressNote("owner@studio.com", new string('x', Tenant.MaxAddressNoteLength), Now);
        var ex = Assert.Throws<InvalidOperationException>(() => tenant.SetAddressNote("owner@studio.com", new string('x', Tenant.MaxAddressNoteLength + 1), Now));

        Assert.Equal(Tenant.MaxAddressNoteLength, tenant.AddressNote!.Length);
        Assert.Equal("tenant.address_note_too_long", ex.Message);
    }

    [Fact]
    public void UpdateStudioSettings_DoesNotWipeTheAddressNote()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.SetAddressNote("owner@studio.com", "2 поверх", Now);

        tenant.UpdateStudioSettings("owner@studio.com", "вул. Сагайдачного, 12", "Київ", null, null, Tenant.DefaultTimeZoneId, null, Now);

        Assert.Equal("2 поверх", tenant.AddressNote);
    }

    [Fact]
    public void UpdateStudioSettings_MapsAppGooGlUrl_IsAccepted()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        tenant.UpdateStudioSettings("owner@studio.com", null, null, null, "https://maps.app.goo.gl/abc123", Tenant.DefaultTimeZoneId, null, Now);

        Assert.Equal("https://maps.app.goo.gl/abc123", tenant.GoogleBusinessProfileUrl);
    }

    [Fact]
    public void UpdateStudioSettings_NullGbpUrl_ClearsField()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.UpdateStudioSettings("owner@studio.com", null, null, null, "https://maps.google.com/?cid=1", Tenant.DefaultTimeZoneId, null, Now);

        tenant.UpdateStudioSettings("owner@studio.com", null, null, null, null, Tenant.DefaultTimeZoneId, null, Now);

        Assert.Null(tenant.GoogleBusinessProfileUrl);
    }

    [Fact]
    public void UpdateStudioSettings_InvalidGbpUrl_Throws()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        var ex = Assert.Throws<InvalidOperationException>(() =>
            tenant.UpdateStudioSettings("owner@studio.com", null, null, null, "https://example.com/maps", Tenant.DefaultTimeZoneId, null, Now));

        Assert.Equal("tenant.invalid_gbp_url", ex.Message);
    }

    [Fact]
    public void UpdateStudioSettings_InvalidTelephone_Throws()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        var ex = Assert.Throws<InvalidOperationException>(() =>
            tenant.UpdateStudioSettings("owner@studio.com", null, null, "not-a-phone", null, Tenant.DefaultTimeZoneId, null, Now));

        Assert.Equal("tenant.invalid_telephone", ex.Message);
    }

    [Fact]
    public void UpdateStudioSettings_BlankNapFields_NormalisedToNull()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        tenant.UpdateStudioSettings("owner@studio.com", "   ", "", "  ", null, Tenant.DefaultTimeZoneId, null, Now);

        Assert.Null(tenant.StreetAddress);
        Assert.Null(tenant.AddressLocality);
        Assert.Null(tenant.Telephone);
    }

    // #5507 — owner ruling: a studio that never opens Studio Settings should already be on the zone its
    // users are in, not UTC. Pinned against the constant, not a repeated literal, so this test fails
    // loudly (rather than silently agreeing with whatever it's testing) if the two ever redefine the
    // same value differently.
    [Fact]
    public void Create_DefaultsTimeZoneToThePlatformDefault()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        Assert.Equal(Tenant.DefaultTimeZoneId, tenant.TimeZoneId);
        Assert.Equal("Europe/Kyiv", tenant.TimeZoneId);
    }

    [Fact]
    public void UpdateStudioSettings_ValidTimeZone_Persists()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        tenant.UpdateStudioSettings("owner@studio.com", null, null, null, null, "Europe/Kyiv", null, Now);

        Assert.Equal("Europe/Kyiv", tenant.TimeZoneId);
    }

    [Fact]
    public void UpdateStudioSettings_InvalidTimeZone_Throws()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        var ex = Assert.Throws<InvalidOperationException>(() =>
            tenant.UpdateStudioSettings("owner@studio.com", null, null, null, null, "Mars/Olympus_Mons", null, Now));

        Assert.Equal("tenant.invalid_timezone", ex.Message);
    }

    [Fact]
    public void UpdateStudioSettings_CoordinatePair_RoundTrips()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        tenant.UpdateStudioSettings(
            "owner@studio.com", "вул. Хрещатик, 1", "Київ", null, null, "Europe/Kyiv", GeoCoordinates.Create(50.4501, 30.5234), Now);

        Assert.Equal(GeoCoordinates.Create(50.4501, 30.5234), tenant.Coordinates);
    }

    [Fact]
    public void UpdateStudioSettings_AddressWithoutCoordinates_IsAccepted()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        tenant.UpdateStudioSettings(
            "owner@studio.com", "вул. Хрещатик, 1", "Київ", null, null, "Europe/Kyiv", null, Now);

        Assert.Equal("вул. Хрещатик, 1", tenant.StreetAddress);
        Assert.Null(tenant.Coordinates);
    }

    [Fact]
    public void UpdateStudioSettings_CoordinatesClearedOnFreeTextEdit()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.UpdateStudioSettings(
            "owner@studio.com", "вул. Хрещатик, 1", "Київ", null, null, "Europe/Kyiv", GeoCoordinates.Create(50.4501, 30.5234), Now);

        tenant.UpdateStudioSettings(
            "owner@studio.com", "вул. Хрещатик, 2", "Київ", null, null, "Europe/Kyiv", null, Now);

        Assert.Equal("вул. Хрещатик, 2", tenant.StreetAddress);
        Assert.Null(tenant.Coordinates);
    }

    [Fact]
    public void UpdateStudioSettings_CoordinatesWithoutStreetAddress_Throws()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        var ex = Assert.Throws<InvalidOperationException>(() =>
            tenant.UpdateStudioSettings(
                "owner@studio.com", "  ", "Київ", null, null, "Europe/Kyiv", GeoCoordinates.Create(50.4501, 30.5234), Now));

        Assert.Equal("tenant.coordinates_require_address", ex.Message);
    }

    // #3745 — the booking-acceptance gate. The control case: a tenant nobody ever gated must keep
    // behaving exactly as every tenant did before this field existed.
    [Fact]
    public void IsBookingOpen_NoGateSet_IsAlwaysOpen()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        Assert.Null(tenant.BookingOpensAtUtc);
        Assert.True(tenant.IsBookingOpen(Now));
        Assert.True(tenant.IsBookingOpen(Now.AddYears(-10)));
    }

    [Fact]
    public void IsBookingOpen_GateInTheFuture_IsClosed()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.SetBookingOpensAt(Now.AddDays(7));

        Assert.False(tenant.IsBookingOpen(Now));
    }

    [Fact]
    public void IsBookingOpen_AtTheGateInstant_IsOpen()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        var opensAt = Now.AddDays(7);
        tenant.SetBookingOpensAt(opensAt);

        Assert.True(tenant.IsBookingOpen(opensAt));
    }

    [Fact]
    public void IsBookingOpen_AfterTheGateInstant_IsOpen()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.SetBookingOpensAt(Now.AddDays(-1));

        Assert.True(tenant.IsBookingOpen(Now));
    }

    [Fact]
    public void SetBookingOpensAt_Null_ReopensBooking()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.SetBookingOpensAt(Now.AddDays(7));

        tenant.SetBookingOpensAt(null);

        Assert.Null(tenant.BookingOpensAtUtc);
        Assert.True(tenant.IsBookingOpen(Now));
    }

    // #5621 — owner ruling (Telegram, 2026-09-14): default 4h, a deliberate change from the previously
    // hardcoded 24h every booking-cancellation caller used to repeat.
    [Fact]
    public void CancellationWindowHours_DefaultsToFourHours()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        Assert.Equal(4, tenant.CancellationWindowHours);
        Assert.Equal(4, Tenant.DefaultCancellationWindowHours);
    }

    [Fact]
    public void SetCancellationWindowHours_SetsTheValue()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        tenant.SetCancellationWindowHours(12);

        Assert.Equal(12, tenant.CancellationWindowHours);
    }

    // Zero is legitimate — a studio may choose to let clients cancel right up until class start.
    [Fact]
    public void SetCancellationWindowHours_Zero_IsAccepted()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        tenant.SetCancellationWindowHours(0);

        Assert.Equal(0, tenant.CancellationWindowHours);
    }

    [Fact]
    public void SetCancellationWindowHours_Negative_Throws()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        var ex = Assert.Throws<InvalidOperationException>(() => tenant.SetCancellationWindowHours(-1));
        Assert.Equal("tenant.invalid_cancellation_window", ex.Message);
    }

    [Fact]
    public void ChangeSlug_NormalizesLikeCreate()
    {
        var tenant = Tenant.Create(Id, "Синтез", "sintez");

        tenant.ChangeSlug("  SYNTEZ  ");

        Assert.Equal("syntez", tenant.Slug);
    }

    [Fact]
    public void ChangeSlug_Blank_Throws()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");

        var ex = Assert.Throws<InvalidOperationException>(() => tenant.ChangeSlug("   "));

        Assert.Equal("tenant.slug_required", ex.Message);
        Assert.Equal("syntez", tenant.Slug);
    }

    // ── #4086 — the studio's brand mark ──

    [Fact]
    public void LogoRef_IsNullOnACreatedTenant()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");

        Assert.Null(tenant.LogoRef);
    }

    [Fact]
    public void SetLogo_StoresTheRef()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");

        tenant.SetLogo("t.9f2c.a71b");

        Assert.Equal("t.9f2c.a71b", tenant.LogoRef);
    }

    [Fact]
    public void SetLogo_Replaces_AnExistingRef()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");
        tenant.SetLogo("t.9f2c.a71b");

        tenant.SetLogo("t.9f2c.c33d");

        Assert.Equal("t.9f2c.c33d", tenant.LogoRef);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void SetLogo_Blank_Throws_AndLeavesTheExistingMarkAlone(string blank)
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");
        tenant.SetLogo("t.9f2c.a71b");

        var ex = Assert.Throws<InvalidOperationException>(() => tenant.SetLogo(blank));

        Assert.Equal("tenant.logo_ref_required", ex.Message);
        Assert.Equal("t.9f2c.a71b", tenant.LogoRef);
    }

    [Fact]
    public void ClearLogo_ReturnsTheStudioToItsInitialDisc()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");
        tenant.SetLogo("t.9f2c.a71b");

        tenant.ClearLogo();

        Assert.Null(tenant.LogoRef);
    }

    [Fact]
    public void ClearLogo_IsIdempotentOnATenantThatNeverHadOne()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");

        tenant.ClearLogo();

        Assert.Null(tenant.LogoRef);
    }

    [Fact]
    public void BillingContactEmail_IsNullOnACreatedTenant()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");

        Assert.Null(tenant.BillingContactEmail);
    }

    [Fact]
    public void SetBillingContactEmail_StoresTheAddress()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");

        tenant.SetBillingContactEmail("owner@studio.com");

        Assert.Equal("owner@studio.com", tenant.BillingContactEmail?.Value);
    }

    [Fact]
    public void SetBillingContactEmail_Invalid_Throws_AndLeavesTheExistingAddressAlone()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");
        tenant.SetBillingContactEmail("owner@studio.com");

        var ex = Assert.Throws<InvalidOperationException>(() => tenant.SetBillingContactEmail("not-an-email"));

        Assert.Equal("tenant.invalid_billing_contact_email", ex.Message);
        Assert.Equal("owner@studio.com", tenant.BillingContactEmail?.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void SetBillingContactEmail_Blank_ClearsTheAddress(string? blank)
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");
        tenant.SetBillingContactEmail("owner@studio.com");

        tenant.SetBillingContactEmail(blank);

        Assert.Null(tenant.BillingContactEmail);
    }

    // The mark is settled by its own verb, so a studio-settings save must not disturb it — the two rows
    // commit independently (page-canon §5a) and a text edit that silently dropped the logo would be
    // invisible until someone looked at the public page.
    [Fact]
    public void UpdateStudioSettings_LeavesTheLogoUntouched()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");
        tenant.SetLogo("t.9f2c.a71b");

        tenant.UpdateStudioSettings(
            "owner@studio.com",
            "вул. Хрещатик, 1",
            "Київ",
            null,
            null,
            "UTC",
            null,
            Now);

        Assert.Equal("t.9f2c.a71b", tenant.LogoRef);
    }

    // ── #5447 — the studio's own words about itself ──
    //
    // Absence is a null About, never an empty one: the public front door renders no region at all for a
    // studio that has written nothing, and «written nothing» must be one state in the aggregate rather
    // than two indistinguishable ones (null and "") that render the same only by the page's own luck.

    [Fact]
    public void SetAbout_StoresTheTrimmedText()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");

        tenant.SetAbout("  Простір для щоденної практики.  ");

        Assert.Equal("Простір для щоденної практики.", tenant.About!.Value.Text);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void SetAbout_Blank_ClearsIt(string? blank)
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");
        tenant.SetAbout("Простір для щоденної практики.");

        tenant.SetAbout(blank);

        Assert.Null(tenant.About);
    }

    [Fact]
    public void ClearAbout_ReturnsTheStudioToHavingWrittenNothing()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");
        tenant.SetAbout("Простір для щоденної практики.");

        tenant.ClearAbout();

        Assert.Null(tenant.About);
    }

    [Fact]
    public void SetAbout_RefusesTextPastTheBound()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");

        var error = Assert.Throws<InvalidOperationException>(
            () => tenant.SetAbout(new string('a', StudioAbout.MaxLength + 1)));

        Assert.Equal("tenant.about_too_long", error.Message);
    }

    [Fact]
    public void SetAbout_AcceptsTextExactlyAtTheBound()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");

        tenant.SetAbout(new string('a', StudioAbout.MaxLength));

        Assert.Equal(StudioAbout.MaxLength, tenant.About!.Value.Text.Length);
    }

    // The About is settled by its own verb, so a studio-settings save must not disturb it — the same
    // guarantee the logo row above has, and for the same reason: a text edit that silently dropped what
    // the studio wrote about itself would be invisible until someone looked at the public page.
    [Fact]
    public void UpdateStudioSettings_LeavesTheAboutUntouched()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");
        tenant.SetAbout("Простір для щоденної практики.");

        tenant.UpdateStudioSettings(
            "owner@studio.com",
            "вул. Хрещатик, 1",
            "Київ",
            null,
            null,
            "UTC",
            null,
            Now);

        Assert.Equal("Простір для щоденної практики.", tenant.About!.Value.Text);
    }

    // #5499 — the studio's own accounts elsewhere, same shared value object and canon order as
    // PractitionerProfile.SocialLinks (#5514): a studio's front door and a practitioner's speak the same
    // language for this region.
    [Fact]
    public void SetSocialLink_ReplacesTheSameNetworkRatherThanAddingASecond()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");

        tenant.SetSocialLink(SocialLink.Create(SocialNetwork.Instagram, "@first"));
        tenant.SetSocialLink(SocialLink.Create(SocialNetwork.Instagram, "@second"));

        var link = Assert.Single(tenant.SocialLinks);
        Assert.Equal("https://instagram.com/second", link.Url);
    }

    // Canon render order is the enum's declaration order, and the aggregate holds it — so neither the
    // public page nor the settings editor has to define an order of its own.
    [Fact]
    public void SocialLinks_AreHeldInCanonOrder_NotInsertionOrder()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");

        tenant.SetSocialLink(SocialLink.Create(SocialNetwork.Website, "https://syntez.example"));
        tenant.SetSocialLink(SocialLink.Create(SocialNetwork.Telegram, "@syntez"));
        tenant.SetSocialLink(SocialLink.Create(SocialNetwork.Instagram, "@syntez"));

        Assert.Equal(
            [SocialNetwork.Instagram, SocialNetwork.Telegram, SocialNetwork.Website],
            tenant.SocialLinks.Select(l => l.Network));
    }

    // The settings tab saves every row as it is left, and most networks are legitimately empty — so
    // clearing a network that was never set has to be a no-op rather than a refusal.
    [Fact]
    public void ClearSocialLink_OnANetworkNeverSet_IsANoOp()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");
        tenant.SetSocialLink(SocialLink.Create(SocialNetwork.Instagram, "@syntez"));

        tenant.ClearSocialLink(SocialNetwork.Viber);

        Assert.Single(tenant.SocialLinks);
    }

    [Fact]
    public void ClearSocialLink_RemovesIt()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");
        tenant.SetSocialLink(SocialLink.Create(SocialNetwork.Telegram, "@syntez"));

        tenant.ClearSocialLink(SocialNetwork.Telegram);

        Assert.Empty(tenant.SocialLinks);
    }

    // ── #5501 — the studio's own curated gallery, mirroring PractitionerProfile.Gallery ──

    [Fact]
    public void AddGalleryItem_AddsItemToGallery()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");
        var item = MediaRef.From("t.aaaabbbbccccdddd.eeeeffffgggghhhh");

        tenant.AddGalleryItem(item);

        Assert.Single(tenant.Gallery);
        Assert.Equal(item.Key, tenant.Gallery.First().Key);
    }

    [Fact]
    public void AddGalleryItem_DuplicateKey_Throws()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");
        var item = MediaRef.From("t.aaaabbbbccccdddd.eeeeffffgggghhhh");
        tenant.AddGalleryItem(item);

        var ex = Assert.Throws<InvalidOperationException>(() => tenant.AddGalleryItem(item));
        Assert.Equal("tenant.gallery_item_exists", ex.Message);
    }

    [Fact]
    public void AddGalleryItem_ExceedsMaximum_Throws()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");
        for (var i = 0; i < 12; i++)
            tenant.AddGalleryItem(MediaRef.From($"t.{Guid.NewGuid():N}.{Guid.NewGuid():N}"));

        var ex = Assert.Throws<InvalidOperationException>(() =>
            tenant.AddGalleryItem(MediaRef.From($"t.{Guid.NewGuid():N}.{Guid.NewGuid():N}")));
        Assert.Equal("tenant.gallery_full", ex.Message);
    }

    [Fact]
    public void RemoveGalleryItem_RemovesFromGallery()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");
        var item = MediaRef.From("t.aaaabbbbccccdddd.eeeeffffgggghhhh");
        tenant.AddGalleryItem(item);

        tenant.RemoveGalleryItem(item);

        Assert.Empty(tenant.Gallery);
    }

    [Fact]
    public void RemoveGalleryItem_NotFound_Throws()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");

        var ex = Assert.Throws<InvalidOperationException>(() =>
            tenant.RemoveGalleryItem(MediaRef.From("t.aaaabbbbccccdddd.eeeeffffgggghhhh")));
        Assert.Equal("tenant.gallery_item_not_found", ex.Message);
    }

    [Fact]
    public void SetDefaultGalleryItem_DesignatesTheItem()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");
        var item = MediaRef.From("t.aaaabbbbccccdddd.eeeeffffgggghhhh");
        tenant.AddGalleryItem(item);

        tenant.SetDefaultGalleryItem(item);

        Assert.Equal(item.Key, tenant.DefaultGalleryItem?.Key);
    }

    [Fact]
    public void SetDefaultGalleryItem_ItemNotInGallery_Throws()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");
        tenant.AddGalleryItem(MediaRef.From("t.aaaabbbbccccdddd.eeeeffffgggghhhh"));

        var ex = Assert.Throws<InvalidOperationException>(() =>
            tenant.SetDefaultGalleryItem(MediaRef.From("t.1111222233334444.5555666677778888")));

        Assert.Equal("tenant.gallery_item_not_found", ex.Message);
        Assert.Null(tenant.DefaultGalleryItem);
    }

    [Fact]
    public void ClearDefaultGalleryItem_RemovesTheDesignation()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");
        var item = MediaRef.From("t.aaaabbbbccccdddd.eeeeffffgggghhhh");
        tenant.AddGalleryItem(item);
        tenant.SetDefaultGalleryItem(item);

        tenant.ClearDefaultGalleryItem();

        Assert.Null(tenant.DefaultGalleryItem);
    }

    [Fact]
    public void RemoveGalleryItem_RemovingTheDefault_ClearsTheDesignation()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");
        var item = MediaRef.From("t.aaaabbbbccccdddd.eeeeffffgggghhhh");
        tenant.AddGalleryItem(item);
        tenant.SetDefaultGalleryItem(item);

        tenant.RemoveGalleryItem(item);

        Assert.Null(tenant.DefaultGalleryItem);
    }

    [Fact]
    public void RemoveGalleryItem_RemovingAnotherPhoto_KeepsTheDefault()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");
        var chosen = MediaRef.From("t.aaaabbbbccccdddd.eeeeffffgggghhhh");
        var other = MediaRef.From("t.1111222233334444.5555666677778888");
        tenant.AddGalleryItem(chosen);
        tenant.AddGalleryItem(other);
        tenant.SetDefaultGalleryItem(chosen);

        tenant.RemoveGalleryItem(other);

        Assert.Equal(chosen.Key, tenant.DefaultGalleryItem?.Key);
    }

    [Fact]
    public void Create_OverLongName_Throws()
    {
        var tooLong = new string('x', Tenant.MaxNameLength + 1);

        var ex = Assert.Throws<InvalidOperationException>(() => Tenant.Create(Id, tooLong, "studio-a"));

        Assert.Equal("tenant.name_too_long", ex.Message);
    }

    [Fact]
    public void Rename_SetsTrimmedName()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        tenant.Rename("  Нова назва  ");

        Assert.Equal("Нова назва", tenant.Name);
    }

    [Fact]
    public void Rename_BlankName_Throws()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        var ex = Assert.Throws<InvalidOperationException>(() => tenant.Rename("   "));

        Assert.Equal("tenant.name_required", ex.Message);
        Assert.Equal("Studio A", tenant.Name);
    }

    [Fact]
    public void Rename_OverLongName_Throws()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        var tooLong = new string('x', Tenant.MaxNameLength + 1);

        var ex = Assert.Throws<InvalidOperationException>(() => tenant.Rename(tooLong));

        Assert.Equal("tenant.name_too_long", ex.Message);
        Assert.Equal("Studio A", tenant.Name);
    }
}
