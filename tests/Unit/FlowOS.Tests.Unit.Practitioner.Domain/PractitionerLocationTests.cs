using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Domain;

public sealed class PractitionerLocationTests
{
    private static PractitionerProfile MakeProfile() =>
        PractitionerProfile.Create(new PlatformActorId(Guid.NewGuid()), "Test Teacher");

    [Fact]
    public void Location_BlankCity_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new Location("   "));
        Assert.Equal("practitioner.location_city_required", ex.Message);
    }

    [Fact]
    public void Location_TooLongCity_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new Location(new string('x', 121)));
        Assert.Equal("practitioner.location_city_too_long", ex.Message);
    }

    [Fact]
    public void Location_TrimsCity()
    {
        var location = new Location("  Kyiv  ");
        Assert.Equal("Kyiv", location.City);
    }

    [Fact]
    public void SetLocation_SetsValueAndRaisesEventOnce()
    {
        var profile = MakeProfile();
        profile.SetLocation(new Location("Lviv"));

        Assert.Equal("Lviv", profile.Location!.Value.City);
        Assert.Single(profile.DomainEvents.OfType<PractitionerLocationSet>());
        Assert.Equal("Lviv", profile.DomainEvents.OfType<PractitionerLocationSet>().Single().City);
    }

    [Fact]
    public void ClearLocation_ResetsToNull()
    {
        var profile = MakeProfile();
        profile.SetLocation(new Location("Lviv"));
        profile.ClearLocation();
        Assert.Null(profile.Location);
    }

    [Fact]
    public void SetLocation_OnDeletedProfile_Throws()
    {
        var profile = MakeProfile();
        profile.Delete();
        var ex = Assert.Throws<InvalidOperationException>(() => profile.SetLocation(new Location("Lviv")));
        Assert.Equal("practitioner.profile_deleted", ex.Message);
    }

    [Fact]
    public void Create_SetsCreatedAtUtc()
    {
        var before = DateTimeOffset.UtcNow;
        var profile = MakeProfile();
        var after = DateTimeOffset.UtcNow;

        Assert.InRange(profile.CreatedAtUtc, before, after);
    }
}
