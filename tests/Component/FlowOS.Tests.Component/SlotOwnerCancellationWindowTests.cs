using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Component;

// #7475 — the window of a slot is its OWNER's, whatever the venue says.
public sealed class SlotOwnerCancellationWindowTests
{
    [Fact]
    public void AStudiosOwnSlot_UsesTheStudiosWindow_NotThePractitioners()
    {
        Assert.Equal(TimeSpan.FromHours(6), SlotOwnerCancellationWindow.Resolve(SlotOwnerKind.Studio, practitionerHours: 24, studioHours: 6));
    }

    [Fact]
    public void ARentedHallOrAStudioLessSlot_UsesThePractitionersWindow_NotTheVenues()
    {
        Assert.Equal(TimeSpan.FromHours(24), SlotOwnerCancellationWindow.Resolve(SlotOwnerKind.Practitioner, practitionerHours: 24, studioHours: 6));
    }

    [Fact]
    public void WithNoStoredValue_EachOwnerFallsBackToItsOwnDefault()
    {
        Assert.Equal(TimeSpan.FromHours(Tenant.DefaultCancellationWindowHours), SlotOwnerCancellationWindow.Resolve(SlotOwnerKind.Studio, null, null));
        Assert.Equal(TimeSpan.FromHours(PractitionerProfile.DefaultCancellationWindowHours), SlotOwnerCancellationWindow.Resolve(SlotOwnerKind.Practitioner, null, null));
    }
}
