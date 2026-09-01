using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Seeding;
using FlowOS.Web.Studios;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #3721 — the reference seed set the studio address and phone only while CREATING the tenant, so a fact
// added to the seed never reached `syntez` on staging, where that tenant has existed for months. The
// phone shipped (#3700), deployed, and did nothing: the storefront renders the call affordance only when
// the field is non-empty, so the miss was silent.
//
// These pin the decision, not the plumbing: a gap is filled, an owner's edit is never overwritten, and a
// tenant that needs nothing produces NO write at all. The last one matters on its own — the seed runs on
// every boot, and a top-up that always wrote would raise a StudioSettingsUpdated event every time.
public class ReferenceSyntezStudioSettingsTopUpTests
{
    // #4871 — synthetic, not the studio's real facts.
    private const string SeededTelephone = "+380000000000";
    private const string SeededStreet = "вул. Тестова, 1";
    private const string SeededLocality = "Київ";
    private const string SeededTimeZone = "Europe/Kyiv";

    private static readonly ReferenceTenantOptions Facts = new()
    {
        Telephone = SeededTelephone,
        StreetAddress = SeededStreet,
    };

    private static Tenant NewTenant() => Tenant.Create(TenantId.New(), "Синтез", "syntez");

    private static Tenant TenantWith(
        string? telephone, string? street = SeededStreet, string? locality = SeededLocality,
        string timeZoneId = SeededTimeZone, string? gbpUrl = null, GeoCoordinates? coordinates = null)
    {
        var tenant = NewTenant();
        tenant.UpdateStudioSettings(
            "owner", street, locality, telephone, gbpUrl, timeZoneId, coordinates, DateTimeOffset.UtcNow);
        return tenant;
    }

    [Fact]
    public void TopUp_AFreshTenant_CarriesEveryFieldTheSeedOwns()
    {
        var command = SyntezStudioFacts.StudioSettingsTopUpFor(NewTenant(), Facts);

        Assert.NotNull(command);
        Assert.Equal(SeededTelephone, command.Telephone);
        Assert.Equal(SeededStreet, command.StreetAddress);
        Assert.Equal(SeededLocality, command.AddressLocality);
        Assert.Equal(SeededTimeZone, command.TimeZoneId);
    }

    // The staging shape exactly: everything else was provisioned long ago, only the phone is missing.
    [Fact]
    public void TopUp_AnExistingTenantMissingOnlyThePhone_FillsIt()
    {
        var command = SyntezStudioFacts.StudioSettingsTopUpFor(TenantWith(telephone: null), Facts);

        Assert.NotNull(command);
        Assert.Equal(SeededTelephone, command.Telephone);
    }

    // NOT TESTED HERE, deliberately, and the absence is the honest half: the production guard is
    // `IsNullOrWhiteSpace`, not `is null`, because staging held an EMPTY telephone column. That state is
    // unreachable through this aggregate — `UpdateStudioSettings` normalises a blank to `null` before it
    // is stored — so a test that passed `""` in here would be exercising the null path under a false
    // name. It was written that way first, and a mutation that removed the whitespace check left all ten
    // tests green, which is how it was caught. A blank arrives only from a row EF materialises directly;
    // proving that needs the database, and until then it rests on the live check on staging.

    [Fact]
    public void TopUp_APhoneTheOwnerSet_IsNeverOverwritten()
    {
        var owners = "+380441234567";

        var command = SyntezStudioFacts.StudioSettingsTopUpFor(TenantWith(telephone: owners), Facts);

        Assert.Null(command);
    }

    // The owner changed the number AND the address still has a gap: the gap is filled, their number is
    // carried through untouched. Filling one field must not resurrect the seed's value for another.
    [Fact]
    public void TopUp_AnOwnerEditBesideAGap_FillsOnlyTheGap()
    {
        var owners = "+380441234567";
        var tenant = TenantWith(telephone: owners, street: null);

        var command = SyntezStudioFacts.StudioSettingsTopUpFor(tenant, Facts);

        Assert.NotNull(command);
        Assert.Equal(owners, command.Telephone);
        Assert.Equal(SeededStreet, command.StreetAddress);
    }

    [Fact]
    public void TopUp_ATenantThatNeedsNothing_WritesNothing()
        => Assert.Null(SyntezStudioFacts.StudioSettingsTopUpFor(TenantWith(telephone: SeededTelephone), Facts));

    // UpdateStudioSettings sets every field at once, so a top-up that omitted one would WIPE it (#3519).
    // These two are the ones the seed has no opinion about and the owner does.
    [Fact]
    public void TopUp_CarriesBackTheFieldsTheSeedDoesNotOwn()
    {
        var coordinates = GeoCoordinates.Create(50.4664, 30.4894);
        var tenant = TenantWith(
            telephone: null, gbpUrl: "https://maps.google.com/?cid=123", coordinates: coordinates);

        var command = SyntezStudioFacts.StudioSettingsTopUpFor(tenant, Facts);

        Assert.NotNull(command);
        Assert.Equal("https://maps.google.com/?cid=123", command.GoogleBusinessProfileUrl);
        Assert.Equal(coordinates, command.Coordinates);
    }

    // A tenant still on the platform default has not chosen UTC — it has chosen nothing.
    [Fact]
    public void TopUp_ATenantStillOnTheDefaultTimeZone_MovesToTheStudioZone()
    {
        var command = SyntezStudioFacts.StudioSettingsTopUpFor(
            TenantWith(telephone: SeededTelephone, timeZoneId: Tenant.DefaultTimeZoneId), Facts);

        Assert.NotNull(command);
        Assert.Equal(SeededTimeZone, command.TimeZoneId);
    }

    [Fact]
    public void TopUp_ATimeZoneTheOwnerChose_IsNeverOverwritten()
    {
        var command = SyntezStudioFacts.StudioSettingsTopUpFor(
            TenantWith(telephone: SeededTelephone, timeZoneId: "Europe/Warsaw"), Facts);

        Assert.Null(command);
    }
}
