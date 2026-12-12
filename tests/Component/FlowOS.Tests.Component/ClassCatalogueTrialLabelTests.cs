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

    private static PublicSlotDto Slot(string eventType, long? price = 50_000, string? discipline = "Yoga", string offer = "None", byte percent = 0) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Йога", Start, Start.AddHours(1), 10, "T", Guid.NewGuid(), discipline, null, price, EventType: eventType, TrialOfferKind: offer, TrialOfferPercent: percent);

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

    // #12660 — a class that offers its own first class shows it even where the studio's policy is off or unknown, with the figure the booking charges.
    [Fact]
    public void AClassOfferingItsFirstClassFree_ShowsZero_WithTheStudioPolicyOff()
    {
        var off = new TrialClassPolicyResult(false, TrialPricingMode.Free, null);
        Assert.Equal(0, ClassCatalogueClient.TrialLabelKopecks(Slot("Class", offer: "Free"), off));
        Assert.Equal(0, ClassCatalogueClient.TrialLabelKopecks(Slot("Class", offer: "Free"), null));
    }

    [Theory]
    [InlineData(50_000L, 20, 40_000L)]
    [InlineData(50_001L, 50, 25_001L)]
    public void AClassOfferingAPercent_ShowsThePriceTheBookingCharges(long price, byte percent, long expected)
    {
        Assert.Equal(expected, ClassCatalogueClient.TrialLabelKopecks(Slot("Class", price, offer: "Percent", percent: percent), null));
    }

    // The class's own offer wins over the studio's fixed price; a class offering nothing keeps the studio's.
    [Fact]
    public void TheClassOwnOffer_WinsOverTheStudioPolicy_AndNoOfferKeepsTheStudioMark()
    {
        Assert.Equal(0, ClassCatalogueClient.TrialLabelKopecks(Slot("Class", offer: "Free"), Discounted));
        Assert.Equal(30_000, ClassCatalogueClient.TrialLabelKopecks(Slot("Class", offer: "None"), Discounted));
    }

    // The offer is a first class of an ordinary class on a priced class of a known discipline, like the studio's.
    [Theory]
    [InlineData("Masterclass", 50_000L, "Yoga")]
    [InlineData("Individual", 50_000L, "Yoga")]
    [InlineData("Class", 0L, "Yoga")]
    [InlineData("Class", 50_000L, null)]
    public void AnOffer_OnAClassTheBookingGivesNoTrial_ShowsNothing(string eventType, long price, string? discipline)
    {
        Assert.Null(ClassCatalogueClient.TrialLabelKopecks(Slot(eventType, price, discipline, offer: "Free"), null));
    }
}
