using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Domain;

// #6311 — the teacher's own cancellation window for a booking on a venue-less class they own. The
// practitioner-side counterpart of Tenant.CancellationWindowHours (#5621).
public sealed class PractitionerCancellationWindowTests
{
    private static PractitionerProfile MakeProfile() =>
        PractitionerProfile.Create(new PlatformActorId(Guid.NewGuid()), "Test Teacher");

    [Fact]
    public void NewProfile_CarriesTheFourHourDefault()
    {
        Assert.Equal(4, MakeProfile().CancellationWindowHours);
        Assert.Equal(PractitionerProfile.DefaultCancellationWindowHours, MakeProfile().CancellationWindowHours);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(12)]
    public void SetCancellationWindowHours_AcceptsZeroAndPositive(int hours)
    {
        var profile = MakeProfile();

        profile.SetCancellationWindowHours(hours);

        Assert.Equal(hours, profile.CancellationWindowHours);
    }

    [Fact]
    public void SetCancellationWindowHours_RefusesNegative()
    {
        var profile = MakeProfile();

        var ex = Assert.Throws<InvalidOperationException>(() => profile.SetCancellationWindowHours(-1));

        Assert.Equal("practitioner.invalid_cancellation_window", ex.Message);
        Assert.Equal(PractitionerProfile.DefaultCancellationWindowHours, profile.CancellationWindowHours);
    }

    [Fact]
    public void SetCancellationWindowHours_OnDeletedProfile_Throws()
    {
        var profile = MakeProfile();
        profile.Delete();

        Assert.Throws<InvalidOperationException>(() => profile.SetCancellationWindowHours(6));
    }
}
