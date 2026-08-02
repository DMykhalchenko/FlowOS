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
    public void Suspend_IsIdempotent()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.Suspend("admin@flowos.app", "reason", Now);

        tenant.Suspend("admin@flowos.app", "reason2", Now);

        Assert.Single(tenant.DomainEvents.OfType<TenantSuspended>());
    }

    [Fact]
    public void Activate_SuspendedTenant_RaisesTenantActivated()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.Suspend("admin@flowos.app", "reason", Now);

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
        tenant.Suspend("admin@flowos.app", "reason", Now);

        tenant.Deactivate("admin@flowos.app", "permanently closed", Now);

        Assert.Equal(TenantStatus.Deactivated, tenant.Status);
        Assert.Single(tenant.DomainEvents.OfType<TenantDeactivated>());
    }

    [Fact]
    public void Suspend_DeactivatedTenant_Throws()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.Deactivate("admin@flowos.app", "reason", Now);

        var ex = Assert.Throws<InvalidOperationException>(() => tenant.Suspend("admin@flowos.app", "r", Now));
        Assert.Equal("tenant.already_deactivated", ex.Message);
    }

    [Fact]
    public void Activate_DeactivatedTenant_Throws()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.Deactivate("admin@flowos.app", "reason", Now);

        var ex = Assert.Throws<InvalidOperationException>(() => tenant.Activate("admin@flowos.app", Now));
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
            null,
            Now);

        Assert.Equal("123 Main St", tenant.StreetAddress);
        Assert.Equal("New York", tenant.AddressLocality);
        // Telephone is now normalized through the PhoneNumber VO (separators stripped).
        Assert.Equal("+15550000000", tenant.Telephone);
        Assert.Equal("https://maps.google.com/?cid=12345", tenant.GoogleBusinessProfileUrl);
        Assert.Single(tenant.DomainEvents.OfType<StudioSettingsUpdated>());
    }

    [Fact]
    public void UpdateStudioSettings_MapsAppGooGlUrl_IsAccepted()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        tenant.UpdateStudioSettings("owner@studio.com", null, null, null, "https://maps.app.goo.gl/abc123", Tenant.DefaultTimeZoneId, null, null, Now);

        Assert.Equal("https://maps.app.goo.gl/abc123", tenant.GoogleBusinessProfileUrl);
    }

    [Fact]
    public void UpdateStudioSettings_NullGbpUrl_ClearsField()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.UpdateStudioSettings("owner@studio.com", null, null, null, "https://maps.google.com/?cid=1", Tenant.DefaultTimeZoneId, null, null, Now);

        tenant.UpdateStudioSettings("owner@studio.com", null, null, null, null, Tenant.DefaultTimeZoneId, null, null, Now);

        Assert.Null(tenant.GoogleBusinessProfileUrl);
    }

    [Fact]
    public void UpdateStudioSettings_InvalidGbpUrl_Throws()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        var ex = Assert.Throws<InvalidOperationException>(() =>
            tenant.UpdateStudioSettings("owner@studio.com", null, null, null, "https://example.com/maps", Tenant.DefaultTimeZoneId, null, null, Now));

        Assert.Equal("tenant.invalid_gbp_url", ex.Message);
    }

    [Fact]
    public void UpdateStudioSettings_InvalidTelephone_Throws()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        var ex = Assert.Throws<InvalidOperationException>(() =>
            tenant.UpdateStudioSettings("owner@studio.com", null, null, "not-a-phone", null, Tenant.DefaultTimeZoneId, null, null, Now));

        Assert.Equal("tenant.invalid_telephone", ex.Message);
    }

    [Fact]
    public void UpdateStudioSettings_BlankNapFields_NormalisedToNull()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        tenant.UpdateStudioSettings("owner@studio.com", "   ", "", "  ", null, Tenant.DefaultTimeZoneId, null, null, Now);

        Assert.Null(tenant.StreetAddress);
        Assert.Null(tenant.AddressLocality);
        Assert.Null(tenant.Telephone);
    }

    [Fact]
    public void Create_DefaultsTimeZoneToUtc()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        Assert.Equal("UTC", tenant.TimeZoneId);
    }

    [Fact]
    public void UpdateStudioSettings_ValidTimeZone_Persists()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        tenant.UpdateStudioSettings("owner@studio.com", null, null, null, null, "Europe/Kyiv", null, null, Now);

        Assert.Equal("Europe/Kyiv", tenant.TimeZoneId);
    }

    [Fact]
    public void UpdateStudioSettings_InvalidTimeZone_Throws()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        var ex = Assert.Throws<InvalidOperationException>(() =>
            tenant.UpdateStudioSettings("owner@studio.com", null, null, null, null, "Mars/Olympus_Mons", null, null, Now));

        Assert.Equal("tenant.invalid_timezone", ex.Message);
    }

    [Fact]
    public void UpdateStudioSettings_CoordinatePair_RoundTrips()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        tenant.UpdateStudioSettings(
            "owner@studio.com", "вул. Хрещатик, 1", "Київ", null, null, "Europe/Kyiv", 50.4501, 30.5234, Now);

        Assert.Equal(50.4501, tenant.Latitude);
        Assert.Equal(30.5234, tenant.Longitude);
    }

    [Fact]
    public void UpdateStudioSettings_AddressWithoutCoordinates_IsAccepted()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        tenant.UpdateStudioSettings(
            "owner@studio.com", "вул. Хрещатик, 1", "Київ", null, null, "Europe/Kyiv", null, null, Now);

        Assert.Equal("вул. Хрещатик, 1", tenant.StreetAddress);
        Assert.Null(tenant.Latitude);
        Assert.Null(tenant.Longitude);
    }

    [Fact]
    public void UpdateStudioSettings_CoordinatesClearedOnFreeTextEdit()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.UpdateStudioSettings(
            "owner@studio.com", "вул. Хрещатик, 1", "Київ", null, null, "Europe/Kyiv", 50.4501, 30.5234, Now);

        tenant.UpdateStudioSettings(
            "owner@studio.com", "вул. Хрещатик, 2", "Київ", null, null, "Europe/Kyiv", null, null, Now);

        Assert.Equal("вул. Хрещатик, 2", tenant.StreetAddress);
        Assert.Null(tenant.Latitude);
        Assert.Null(tenant.Longitude);
    }

    [Theory]
    [InlineData(50.4501, null)]
    [InlineData(null, 30.5234)]
    public void UpdateStudioSettings_HalfCoordinatePair_Throws(double? latitude, double? longitude)
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        var ex = Assert.Throws<InvalidOperationException>(() =>
            tenant.UpdateStudioSettings(
                "owner@studio.com", "вул. Хрещатик, 1", "Київ", null, null, "Europe/Kyiv", latitude, longitude, Now));

        Assert.Equal("tenant.invalid_coordinates", ex.Message);
    }

    [Theory]
    [InlineData(91, 30.5234)]
    [InlineData(-91, 30.5234)]
    [InlineData(50.4501, 181)]
    [InlineData(50.4501, -181)]
    public void UpdateStudioSettings_OutOfRangeCoordinates_Throws(double latitude, double longitude)
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        var ex = Assert.Throws<InvalidOperationException>(() =>
            tenant.UpdateStudioSettings(
                "owner@studio.com", "вул. Хрещатик, 1", "Київ", null, null, "Europe/Kyiv", latitude, longitude, Now));

        Assert.Equal("tenant.invalid_coordinates", ex.Message);
    }

    [Fact]
    public void UpdateStudioSettings_CoordinatesWithoutStreetAddress_Throws()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        var ex = Assert.Throws<InvalidOperationException>(() =>
            tenant.UpdateStudioSettings(
                "owner@studio.com", "  ", "Київ", null, null, "Europe/Kyiv", 50.4501, 30.5234, Now));

        Assert.Equal("tenant.coordinates_require_address", ex.Message);
    }
}
