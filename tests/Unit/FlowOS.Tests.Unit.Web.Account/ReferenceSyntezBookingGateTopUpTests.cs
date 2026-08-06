using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Seeding;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #3745 — the booking-acceptance gate top-up: same fill-if-missing discipline as
// ReferenceSyntezStudioSettingsTopUpTests (#3721/#3724). A gap is filled once; an owner's later edit
// (or this seed's own prior run) is never overwritten, and a tenant that already carries a gate produces
// no write at all.
public class ReferenceSyntezBookingGateTopUpTests
{
    private static Tenant NewTenant(string timeZoneId = "Europe/Kyiv")
    {
        var tenant = Tenant.Create(TenantId.New(), "Сінтез", "sintez");
        if (timeZoneId != Tenant.DefaultTimeZoneId)
        {
            tenant.UpdateStudioSettings(
                "owner", null, null, null, null, timeZoneId, null, DateTimeOffset.UtcNow);
        }
        return tenant;
    }

    [Fact]
    public void TopUp_ATenantWithNoGate_SetsTheLaunchDate()
    {
        var command = ReferenceSyntezScenario.BookingGateTopUpFor(NewTenant());

        Assert.NotNull(command);
        Assert.NotNull(command.BookingOpensAtUtc);
        // 2026-08-28 studio-local (Europe/Kyiv, UTC+3 in August) midnight == 2026-08-27T21:00:00Z.
        Assert.Equal(new DateTimeOffset(2026, 8, 27, 21, 0, 0, TimeSpan.Zero), command.BookingOpensAtUtc);
    }

    [Fact]
    public void TopUp_ATenantWithAGateAlreadySet_WritesNothing()
    {
        var tenant = NewTenant();
        tenant.SetBookingOpensAt(DateTimeOffset.UtcNow.AddDays(3));

        Assert.Null(ReferenceSyntezScenario.BookingGateTopUpFor(tenant));
    }

    // Known limitation, pinned rather than hidden: fill-if-missing reads `null` as "never gated" —
    // it cannot tell that apart from "an owner explicitly reopened booking early" (the same field carries
    // both). So a re-run would set the gate again. This is the same asymmetry `StudioSettingsTopUpFor`
    // already accepts for a cleared telephone (`IsNullOrWhiteSpace`, not "was it ever set") — not a defect
    // introduced here, but worth a named test so a future change to the seed's cadence does not surprise
    // whoever finds it.
    [Fact]
    public void TopUp_ANullGate_CannotDistinguishNeverSetFromExplicitlyReopened()
    {
        var tenant = NewTenant();
        tenant.SetBookingOpensAt(DateTimeOffset.UtcNow.AddDays(3));
        tenant.SetBookingOpensAt(null);

        var command = ReferenceSyntezScenario.BookingGateTopUpFor(tenant);

        Assert.NotNull(command);
    }

    [Fact]
    public void TopUp_UsesTheStudioTimeZone_NotAHardcodedOne()
    {
        var kyivCommand = ReferenceSyntezScenario.BookingGateTopUpFor(NewTenant("Europe/Kyiv"));
        var nyCommand = ReferenceSyntezScenario.BookingGateTopUpFor(NewTenant("America/New_York"));

        Assert.NotEqual(kyivCommand!.BookingOpensAtUtc, nyCommand!.BookingOpensAtUtc);
    }

    // A tenant still on the platform default has not chosen UTC — same fallback
    // TopUpStudioSettingsAsync/StudioSettingsTopUpFor already applies to this seed's own timezone constant.
    [Fact]
    public void TopUp_ATenantStillOnTheDefaultTimeZone_UsesTheSeedsStudioZone()
    {
        var kyivCommand = ReferenceSyntezScenario.BookingGateTopUpFor(NewTenant("Europe/Kyiv"));
        var defaultCommand = ReferenceSyntezScenario.BookingGateTopUpFor(NewTenant(Tenant.DefaultTimeZoneId));

        Assert.Equal(kyivCommand!.BookingOpensAtUtc, defaultCommand!.BookingOpensAtUtc);
    }
}
