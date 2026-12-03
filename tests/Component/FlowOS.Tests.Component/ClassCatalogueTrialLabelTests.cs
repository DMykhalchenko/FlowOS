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

    private static PublicSlotDto Slot(string eventType, long? price = 50_000, string? discipline = "Yoga") =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Йога", Start, Start.AddHours(1), 10, "T", Guid.NewGuid(), discipline, null, price, EventType: eventType);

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

    // #12055 — the label is what the booking would be charged: the order is written at the lower of the policy and the class price.
    [Fact]
    public void AClassCheaperThanTheTrialPrice_ShowsTheClassPrice()
    {
        Assert.Equal(20_000, ClassCatalogueClient.TrialLabelKopecks(Slot("Class", price: 20_000), Discounted));
    }

    // #12055 — the booking offers no trial on a free or unpriced class, or one with no discipline, so the row advertises none.
    [Theory]
    [InlineData(0L, "Yoga")]
    [InlineData(null, "Yoga")]
    [InlineData(50_000L, null)]
    public void AFreeOrUnpricedClass_OrOneWithoutADiscipline_ShowsNoTrialPrice(long? price, string? discipline)
    {
        Assert.Null(ClassCatalogueClient.TrialLabelKopecks(Slot("Class", price, discipline), Discounted));
    }
}
