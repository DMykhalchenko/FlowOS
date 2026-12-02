// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.ClassCatalogue;
using Xunit;

namespace FlowOS.Tests.Component;

// #11986 — a catalogue row shows the trial price only where a booking would get it: an ordinary class, one-off (Class) or recurring
// (Series), of a studio whose trial policy is on. A masterclass or an individual session is never advertised with it.
public sealed class ClassCatalogueTrialLabelTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 3, 8, 30, 0, TimeSpan.Zero);
    private static readonly TrialClassPolicyResult Discounted = new(true, TrialPricingMode.Discounted, 30_000);

    private static PublicSlotDto Slot(string eventType) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Йога", Start, Start.AddHours(1), 10, "T", Guid.NewGuid(), "Yoga", null, 50_000, EventType: eventType);

    [Theory]
    [InlineData("Class")]
    [InlineData("Series")]
    public void AnOrdinaryClass_OneOffOrRecurring_ShowsTheTrialPrice(string eventType)
    {
        Assert.Equal(30_000, ClassCatalogueClient.TrialLabelKopecks(Slot(eventType), Discounted));
    }

    [Theory]
    [InlineData("Masterclass")]
    [InlineData("Individual")]
    public void AMasterclassOrAnIndividualSession_ShowsNoTrialPrice(string eventType)
    {
        Assert.Null(ClassCatalogueClient.TrialLabelKopecks(Slot(eventType), Discounted));
    }

    [Fact]
    public void APolicyThatIsOffOrUnknown_ShowsNoTrialPrice()
    {
        Assert.Null(ClassCatalogueClient.TrialLabelKopecks(Slot("Series"), new TrialClassPolicyResult(false, TrialPricingMode.Discounted, 30_000)));
        Assert.Null(ClassCatalogueClient.TrialLabelKopecks(Slot("Series"), null));
    }

    [Fact]
    public void AFreeTrial_ShowsZero()
    {
        Assert.Equal(0, ClassCatalogueClient.TrialLabelKopecks(Slot("Class"), new TrialClassPolicyResult(true, TrialPricingMode.Free, null)));
    }
}
