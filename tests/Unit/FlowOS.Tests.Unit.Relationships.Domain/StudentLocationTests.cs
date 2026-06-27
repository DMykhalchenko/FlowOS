using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

public sealed class StudentLocationTests
{
    private static StudentProfile MakeProfile() =>
        StudentProfile.Provision(new PlatformActorId(Guid.NewGuid()), "Test Student");

    [Fact]
    public void Location_BlankCity_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new Location("   "));
        Assert.Equal("student.location_city_required", ex.Message);
    }

    [Fact]
    public void Location_TooLongCity_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new Location(new string('x', 121)));
        Assert.Equal("student.location_city_too_long", ex.Message);
    }

    [Fact]
    public void Location_TrimsCity()
    {
        var location = new Location("  Odesa  ");
        Assert.Equal("Odesa", location.City);
    }

    [Fact]
    public void SetLocation_SetsValueAndRaisesEventOnce()
    {
        var profile = MakeProfile();
        profile.SetLocation(new Location("Kharkiv"));

        Assert.Equal("Kharkiv", profile.Location!.Value.City);
        var raised = profile.DomainEvents.OfType<StudentLocationSet>().Single();
        Assert.Equal("Kharkiv", raised.City);
    }

    [Fact]
    public void Provision_SetsCreatedAtUtc()
    {
        var before = DateTimeOffset.UtcNow;
        var profile = MakeProfile();
        var after = DateTimeOffset.UtcNow;

        Assert.InRange(profile.CreatedAtUtc, before, after);
    }
}
