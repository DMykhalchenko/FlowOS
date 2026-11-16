// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Web.SEO;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// #9977, baseline §5 — the Person on /p/{slug}: wrapped in ProfilePage as its mainEntity, with an @id, the face, the first sentence of the bio, knowsAbout in the page's language, affiliation to the spaces they teach at by those
// spaces' @id, and their own accounts. A property with no data is omitted, never emitted empty.
public sealed class PersonProfilePageJsonLdTests
{
    private const string Url = "https://flowos.in.ua/p/anna";

    private static JsonElement Person(JsonLdSchemas.PersonFacts facts) =>
        JsonDocument.Parse(JsonLdSchemas.ProfilePage(facts)).RootElement.GetProperty("mainEntity");

    private static JsonLdSchemas.PersonFacts Full() => new(
        "Анна Коваль", Url, "https://flowos.in.ua/media/anna", "Викладаю хатха-йогу п'ятнадцять років. Працюю з початківцями.",
        ["Хатха-йога", "Пілатес"], ["https://flowos.in.ua/s/syntez#business", "https://flowos.in.ua/s/lotus#business"], ["https://instagram.com/anna", "https://t.me/anna"]);

    [Fact]
    public void TheProfilePageHasThePersonAsItsMainEntity_WithAnIdOfItsOwn()
    {
        var doc = JsonDocument.Parse(JsonLdSchemas.ProfilePage(Full())).RootElement;

        Assert.Equal("https://schema.org", doc.GetProperty("@context").GetString());
        Assert.Equal("ProfilePage", doc.GetProperty("@type").GetString());
        var person = doc.GetProperty("mainEntity");
        Assert.Equal("Person", person.GetProperty("@type").GetString());
        Assert.Equal($"{Url}#person", person.GetProperty("@id").GetString());
        Assert.Equal(Url, person.GetProperty("url").GetString());
    }

    [Fact]
    public void ItCarriesTheFace_TheFirstSentenceOfTheBio_TheDisciplinesInTheirDisplayLanguage_AndTheAccounts()
    {
        var person = Person(Full());

        Assert.Equal("https://flowos.in.ua/media/anna", person.GetProperty("image").GetString());
        Assert.Equal("Викладаю хатха-йогу п'ятнадцять років.", person.GetProperty("description").GetString());
        Assert.Equal(["Хатха-йога", "Пілатес"], person.GetProperty("knowsAbout").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(["https://instagram.com/anna", "https://t.me/anna"], person.GetProperty("sameAs").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    public void TheAffiliationIsTheSpacesByTheirBusinessId_NotAStringOfNames()
    {
        var affiliation = Person(Full()).GetProperty("affiliation").EnumerateArray().ToList();

        Assert.Equal(["https://flowos.in.ua/s/syntez#business", "https://flowos.in.ua/s/lotus#business"], affiliation.Select(a => a.GetProperty("@id").GetString()));
    }

    [Fact]
    public void APropertyWithNoData_IsOmitted_NeverEmitted()
    {
        var person = Person(new JsonLdSchemas.PersonFacts("Анна", Url, null, "   ", [], [], []));

        foreach (var absent in new[] { "image", "description", "knowsAbout", "affiliation", "sameAs" })
            Assert.False(person.TryGetProperty(absent, out _), $"{absent} must be omitted when there is no data");
        Assert.Equal("Анна", person.GetProperty("name").GetString());
    }

    [Theory]
    [InlineData("Перше речення. Друге.", "Перше речення.")]
    [InlineData("Без крапки в кінці", "Без крапки в кінці")]
    [InlineData("Питання? Так.", "Питання?")]
    [InlineData("Рядок один\nРядок два", "Рядок один")]
    [InlineData("Версія 2.5 курсу. Далі.", "Версія 2.5 курсу.")]
    [InlineData("  \n ", null)]
    [InlineData(null, null)]
    public void TheDescriptionIsTheFirstSentence(string? bio, string? expected) =>
        Assert.Equal(expected, JsonLdSchemas.FirstSentence(bio));

    [Fact]
    public void ALongSentenceIsCutAtAWord_WithinThreeHundredCharacters()
    {
        var bio = string.Join(' ', Enumerable.Repeat("слово", 120));

        var sentence = JsonLdSchemas.FirstSentence(bio)!;

        Assert.InRange(sentence.Length, 1, 301);
        Assert.EndsWith("…", sentence);
        Assert.DoesNotContain("слов…", sentence.Replace("слово…", string.Empty));
    }
}

// #9977 — the first class, named as the page names it, as one Offer: free is a price of 0, a discounted one carries its price, UAH, and a list of plans keeps its own offers first.
public sealed class FirstClassOfferJsonLdTests
{
    private const string Business = "https://example.com/s/s#business";

    private static JsonElement Offer(string json) =>
        JsonDocument.Parse(json).RootElement.GetProperty("makesOffer")[0];

    [Fact]
    public void ADiscountedFirstClass_IsAnOfferNamedAsThePageNamesIt_InHryvnias()
    {
        var offer = Offer(JsonLdSchemas.FirstClassOffer(Business, "Перше заняття — 300 ₴", 30_000));

        Assert.Equal("Offer", offer.GetProperty("@type").GetString());
        Assert.Equal("Перше заняття — 300 ₴", offer.GetProperty("name").GetString());
        Assert.Equal("300.00", offer.GetProperty("price").GetString());
        Assert.Equal("UAH", offer.GetProperty("priceCurrency").GetString());
    }

    [Fact]
    public void AFreeFirstClass_IsAPriceOfZero() =>
        Assert.Equal("0.00", Offer(JsonLdSchemas.FirstClassOffer(Business, "Перше заняття безкоштовне", 0)).GetProperty("price").GetString());

    [Fact]
    public void WithPlans_TheFirstClassComesAfterThemAsOneMoreItem_AndWithoutItTheListIsAsItWas()
    {
        var with = JsonDocument.Parse(JsonLdSchemas.MembershipOffers(Business, [], ("Перше заняття — 300 ₴", 30_000))).RootElement.GetProperty("makesOffer");
        var without = JsonDocument.Parse(JsonLdSchemas.MembershipOffers(Business, [])).RootElement.GetProperty("makesOffer");

        Assert.Equal(1, with.GetArrayLength());
        Assert.Equal("Перше заняття — 300 ₴", with[0].GetProperty("name").GetString());
        Assert.Equal(0, without.GetArrayLength());
    }
}
