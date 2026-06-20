using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.Modules.Practitioner.Domain.HostFacet;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Domain;

// RES-005: host facet activation is ownership-agnostic (no studio/TenantId).
// RES-010: mutual confirmation — ≥2 distinct people confirm presence; trust is not inflated.
public sealed class HostFacetActivationTests
{
    [Fact]
    public void Open_WithoutStudio_CreatesActiveActivation()
    {
        var host = PlatformActorId.New();
        var geo = GeoCoordinates.Create(50.45, 30.52);

        var activation = HostFacetActivation.Open(host, geo);

        Assert.Equal(HostFacetStatus.Active, activation.Status);
        Assert.Equal(host, activation.HostActorId);
        Assert.Equal(geo, activation.Location);
        Assert.False(activation.IsPresenceConfirmed);
    }

    [Fact]
    public void Open_WithoutGeoMetadata_LocationIsNull()
    {
        var activation = HostFacetActivation.Open(PlatformActorId.New(), location: null);

        Assert.Null(activation.Location);
        Assert.Equal(HostFacetStatus.Active, activation.Status);
    }

    [Fact]
    public void Open_RaisesHostFacetActivatedEvent()
    {
        var host = PlatformActorId.New();
        var activation = HostFacetActivation.Open(host, null);

        var evt = Assert.Single(activation.DomainEvents.OfType<HostFacetActivated>());
        Assert.Equal(activation.Id, evt.ActivationId);
        Assert.Equal(host, evt.HostActorId);
    }

    [Fact]
    public void RecordConfirmation_OneConfirmer_NotConfirmedYet()
    {
        var host = PlatformActorId.New();
        var activation = HostFacetActivation.Open(host, null);

        activation.RecordConfirmation(host);

        Assert.False(activation.IsPresenceConfirmed);
        Assert.Equal(HostFacetStatus.Active, activation.Status);
    }

    [Fact]
    public void RecordConfirmation_TwoDistinctPeople_PresenceConfirmed()
    {
        // RES-010: host self-confirms + 1 participant = 2 distinct = confirmed.
        var host = PlatformActorId.New();
        var participant = PlatformActorId.New();
        var activation = HostFacetActivation.Open(host, null);

        activation.RecordConfirmation(host);
        activation.RecordConfirmation(participant);

        Assert.True(activation.IsPresenceConfirmed);
        Assert.Equal(HostFacetStatus.PresenceConfirmed, activation.Status);
    }

    [Fact]
    public void RecordConfirmation_TwoDistinct_RaisesPresenceConfirmedEvent()
    {
        var host = PlatformActorId.New();
        var participant = PlatformActorId.New();
        var activation = HostFacetActivation.Open(host, null);

        activation.RecordConfirmation(host);
        activation.RecordConfirmation(participant);

        Assert.Contains(activation.DomainEvents, e => e is HostFacetPresenceConfirmed);
    }

    [Fact]
    public void RecordConfirmation_SamePersonTwice_CountsOnce()
    {
        // RES-010: distinct people — same person twice does not inflate the count.
        var host = PlatformActorId.New();
        var activation = HostFacetActivation.Open(host, null);

        activation.RecordConfirmation(host);
        activation.RecordConfirmation(host);

        Assert.False(activation.IsPresenceConfirmed);
        Assert.Equal(HostFacetStatus.Active, activation.Status);
    }

    [Fact]
    public void RecordConfirmation_AfterClose_Throws()
    {
        var host = PlatformActorId.New();
        var activation = HostFacetActivation.Open(host, null);
        activation.Close();

        var ex = Assert.Throws<InvalidOperationException>(
            () => activation.RecordConfirmation(PlatformActorId.New()));

        Assert.Equal("act.occurrence_already_sealed", ex.Message);
    }

    [Fact]
    public void Close_IsIdempotent()
    {
        var activation = HostFacetActivation.Open(PlatformActorId.New(), null);
        activation.Close();
        activation.Close();

        Assert.Equal(HostFacetStatus.Closed, activation.Status);
    }

    [Fact]
    public void Open_WithValidGeoCoordinates_StoresLocation()
    {
        var geo = GeoCoordinates.Create(48.46, 35.04);
        var activation = HostFacetActivation.Open(PlatformActorId.New(), geo);

        Assert.Equal(48.46, activation.Location!.Value.Latitude);
        Assert.Equal(35.04, activation.Location!.Value.Longitude);
    }

    [Fact]
    public void GeoCoordinates_OutOfRangeLat_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GeoCoordinates.Create(91.0, 0.0));
    }

    [Fact]
    public void GeoCoordinates_OutOfRangeLon_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GeoCoordinates.Create(0.0, 181.0));
    }
}
