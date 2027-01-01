// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Localization;
using FlowOS.Web.SEO;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace FlowOS.Tests.Component;

// #9979 — the meta descriptions are built from the page's data (visibility baseline §6.3): a clause with no data is dropped,
// the Ukrainian count noun takes its three forms, and a page with nothing to say about itself keeps the line it had.
public sealed class PublicMetaDescriptionsTests : FlowOSTestContext
{
    private static readonly CultureInfo Uk = new("uk");

    private static void InUkrainian(Action body)
    {
        var original = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = Uk;
            body();
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = original;
        }
    }

    private IStringLocalizer<PublicResource> L => Services.GetRequiredService<IStringLocalizer<PublicResource>>();

    private static readonly TrialClassPolicyResult Free = new(true, TrialPricingMode.Free, null);

    // #14050 — Bing marks a longer description as an error, and every search engine cuts it.
    [Theory]
    [InlineData("uk", "FlowOS не бере відсотка з вашого доходу.")]
    [InlineData("en", "FlowOS takes no cut of your income.")]
    public void TheHomeDescription_FitsASearchResult(string culture, string lastSentence)
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            var text = L["Home.MetaDescription"];

            Assert.False(text.ResourceNotFound);
            Assert.InRange(text.Value.Length, 90, 160);
            Assert.EndsWith(lastSentence, text.Value, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    [Theory]
    [InlineData(1, "1 заняття цього тижня")]
    [InlineData(2, "2 заняття цього тижня")]
    [InlineData(5, "5 занять цього тижня")]
    [InlineData(11, "11 занять цього тижня")]
    [InlineData(21, "21 заняття цього тижня")]
    [InlineData(24, "24 заняття цього тижня")]
    public void StudioHome_CountNounTakesItsUkrainianForm(int count, string expected) => InUkrainian(() =>
    {
        var text = PublicMetaDescriptions.StudioHome(L, Uk, "Простір Дихання", null, null, count, null, null);

        Assert.Contains(expected, text);
    });

    // #10213 — «йога на Подолі» needs the word on the page: the title takes the locative, the address line takes the district before the city.
    [Fact]
    public void StudioTitleAndAddressLine_NameTheDistrict_WhenThereIsOne() => InUkrainian(() =>
    {
        var podil = new FlowOS.BuildingBlocks.Domain.Catalogue.District("podil", "Поділ", "на Подолі");

        Assert.Equal("Синтез — простір на Подолі", PublicMetaDescriptions.StudioTitle(L, "Синтез", podil));
        Assert.Equal("Синтез — простір", PublicMetaDescriptions.StudioTitle(L, "Синтез", null));

        var text = PublicMetaDescriptions.StudioHome(L, Uk, "Синтез", "вул. Юрківська, 28", PublicMetaDescriptions.CityWithDistrict("Київ", podil), 0, null, null);
        Assert.StartsWith("Синтез — вул. Юрківська, 28, Поділ, Київ.", text);
        Assert.Equal("Київ", PublicMetaDescriptions.CityWithDistrict("Київ", null));
        Assert.Null(PublicMetaDescriptions.CityWithDistrict(null, null));
    });

    [Fact]
    public void StudioHome_UsesEveryClauseThatHasData() => InUkrainian(() =>
    {
        var text = PublicMetaDescriptions.StudioHome(L, Uk, "Простір Дихання", "вул. Сагайдачного, 12", "Київ", 5, 30_000, Free);

        Assert.Equal(
            "Простір Дихання — вул. Сагайдачного, 12, Київ. 5 занять цього тижня, від 300 ₴. Перше заняття — безкоштовно.",
            text);
    });

    [Fact]
    public void StudioHome_DropsAClauseWithNoData_AndNeverPadsIt() => InUkrainian(() =>
    {
        var noPrice = PublicMetaDescriptions.StudioHome(L, Uk, "Простір Дихання", null, "Київ", 3, 0, null);
        var discounted = PublicMetaDescriptions.StudioHome(L, Uk, "Простір Дихання", null, null, 0, null, new(true, TrialPricingMode.Discounted, 15_050));

        Assert.Equal("Простір Дихання — Київ. 3 заняття цього тижня.", noPrice);
        Assert.Equal("Перше заняття — 150,50 ₴.", discounted);
        Assert.DoesNotContain("безкоштовно", discounted);
    });

    [Fact]
    public void StudioHome_WithNothingToSay_KeepsTheLineItHadBefore() => InUkrainian(() =>
    {
        var text = PublicMetaDescriptions.StudioHome(L, Uk, "Простір Дихання", null, null, 0, null, new(false, TrialPricingMode.Free, null));

        Assert.Equal("Простір Дихання" + L["StudioHome.MetaDescriptionSuffix"].Value, text);
    });

    [Fact]
    public void StudioClasses_NamesTheScheduleItsCountAndTheAddress() => InUkrainian(() =>
    {
        var text = PublicMetaDescriptions.StudioClasses(L, Uk, "Простір Дихання", "вул. Сагайдачного, 12", "Київ", 22);

        Assert.Equal("Розклад Простір Дихання: 22 заняття на 14 днів. вул. Сагайдачного, 12, Київ. Запис онлайн.", text);
        Assert.Equal(
            "Простір Дихання" + L["StudioClasses.MetaDescriptionSuffix"].Value,
            PublicMetaDescriptions.StudioClasses(L, Uk, "Простір Дихання", null, null, 0));
    });

    [Fact]
    public void Practitioner_NamesDisciplinesCityAndTheNextClass() => InUkrainian(() =>
    {
        var text = PublicMetaDescriptions.Practitioner(L, Uk, "Олена Коваль", ["Хатха-йога", "Пілатес"], "Київ", "13 лист., 19:00", "Простір Дихання", 30_000);
        var bare = PublicMetaDescriptions.Practitioner(L, Uk, "Олена Коваль", [], null, null, null, null);

        Assert.Equal("Олена Коваль — Хатха-йога, Пілатес, Київ. Найближче заняття: 13 лист., 19:00, Простір Дихання, 300 ₴.", text);
        Assert.Equal("Олена Коваль" + L["PractitionerPublic.MetaDescriptionSuffix"].Value, bare);
    });

    [Theory]
    [InlineData("Ціни", "Простір Дихання", "Київ", "Ціни — Простір Дихання, Київ")]
    [InlineData("Ціни", "Простір Дихання", null, "Ціни — Простір Дихання")]
    [InlineData("Ціни", null, null, "Ціни")]
    public void ContentTitle_IsPageSpaceCity_WithEachMissingPartDropped(string title, string? space, string? city, string expected) =>
        Assert.Equal(expected, PublicMetaDescriptions.ContentTitle(title, space, city));

    // D52-V1 (#10025): the visible sentence and the meta description are one builder — the description is «{Name} — » + the sentence.
    // #10315 — the titles name what is taught and where, a part with no data is dropped, and the product name follows the em dash (page-canon §1).
    private static readonly FlowOS.BuildingBlocks.Domain.Catalogue.District Podil = new("podil", "Поділ", "на Подолі");

    private static void InEnglish(Action body)
    {
        var original = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo("en");
            body();
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = original;
        }
    }

    [Fact]
    public void StudioTitle_NamesUpToThreeDisciplinesAndThePlace() => InUkrainian(() =>
        Assert.Equal(
            "Синтез · Хатха-йога, Пілатес, Стретчинг · Поділ, Київ — FlowOS",
            PublicMetaDescriptions.StudioTitle(L, "Синтез", Podil, "Київ", ["Хатха-йога", "Пілатес", "Стретчинг"])));

    [Fact]
    public void StudioTitle_DropsAMissingPart() => InUkrainian(() =>
    {
        Assert.Equal("Синтез · Київ — FlowOS", PublicMetaDescriptions.StudioTitle(L, "Синтез", null, "Київ", []));
        Assert.Equal("Синтез · Хатха-йога — FlowOS", PublicMetaDescriptions.StudioTitle(L, "Синтез", null, null, ["Хатха-йога", "хатха-йога", " "]));
    });

    [Fact]
    public void StudioTitle_WithNothingToName_KeepsTheEarlierTitle() => InUkrainian(() =>
        Assert.Equal("Синтез — простір", PublicMetaDescriptions.StudioTitle(L, "Синтез", null, null, [])));

    [Fact]
    public void StudioClassesTitle_LeadsWithTheSchedule() => InUkrainian(() =>
    {
        Assert.Equal("Розклад занять: Синтез · Поділ, Київ — FlowOS", PublicMetaDescriptions.StudioClassesTitle(L, "Синтез", Podil, "Київ"));
        Assert.Equal("Розклад занять: Синтез — FlowOS", PublicMetaDescriptions.StudioClassesTitle(L, "Синтез", null, null));
    });

    [Fact]
    public void PractitionerTitle_NamesTheRoleTheDisciplinesAndTheCity() => InUkrainian(() =>
    {
        Assert.Equal("Ольга Русіна · викладач · Медитація, Йога · Київ — FlowOS", PublicMetaDescriptions.PractitionerTitle(L, "Ольга Русіна", ["Медитація", "Йога"], "Київ"));
        Assert.Equal("Ольга Русіна · викладач · Київ — FlowOS", PublicMetaDescriptions.PractitionerTitle(L, "Ольга Русіна", [], "Київ"));
        Assert.Equal("Ольга Русіна — FlowOS", PublicMetaDescriptions.PractitionerTitle(L, "Ольга Русіна", [], null));
    });

    [Fact]
    public void Titles_AreEnglishOnAnEnglishPage() => InEnglish(() =>
    {
        Assert.Equal("Olha Rusina · instructor · Yoga · Kyiv — FlowOS", PublicMetaDescriptions.PractitionerTitle(L, "Olha Rusina", ["Yoga"], "Kyiv"));
        Assert.Equal("Class schedule: Syntez · Kyiv — FlowOS", PublicMetaDescriptions.StudioClassesTitle(L, "Syntez", null, "Kyiv"));
    });

    [Fact]
    public void StudioFacts_IsTheDescriptionWithoutTheName() => InUkrainian(() =>
    {
        var facts = PublicMetaDescriptions.StudioFacts(L, Uk, "вул. Сагайдачного, 12", "Київ", 24, 25_000, Free);

        Assert.Equal("вул. Сагайдачного, 12, Київ. 24 заняття цього тижня, від 250\u00A0₴. Перше заняття — безкоштовно.", facts);
        Assert.Equal("Простір Дихання — " + facts, PublicMetaDescriptions.StudioHome(L, Uk, "Простір Дихання", "вул. Сагайдачного, 12", "Київ", 24, 25_000, Free));
    });

    [Fact]
    public void StudioFacts_WithNothingToSay_IsNull() => InUkrainian(() =>
        Assert.Null(PublicMetaDescriptions.StudioFacts(L, Uk, null, null, 0, null, null)));

    // #13794 — the city alone repeats the eyebrow right above it: the taught disciplines stand there, or nothing; the description keeps the city.
    [Fact]
    public void StudioFacts_WithOnlyTheCity_NamesWhatIsTaught_OrSaysNothing() => InUkrainian(() =>
    {
        Assert.Equal("Хатха · Віньяса · Пілатес", PublicMetaDescriptions.StudioFacts(L, Uk, null, "Київ", 0, null, null, ["Хатха", "Віньяса", "Пілатес", "Медитація"]));
        Assert.Null(PublicMetaDescriptions.StudioFacts(L, Uk, " ", "Поділ, Київ", 0, null, null, []));
        Assert.Equal("вул. Нова, 1, Київ.", PublicMetaDescriptions.StudioFacts(L, Uk, "вул. Нова, 1", "Київ", 0, null, null, ["Хатха"]));
        Assert.Equal("Київ. 5 занять цього тижня.", PublicMetaDescriptions.StudioFacts(L, Uk, null, "Київ", 5, null, null, ["Хатха"]));
        Assert.Equal("Простір — Київ. Хатха.", PublicMetaDescriptions.StudioHome(L, Uk, "Простір", null, "Київ", 0, null, null, ["Хатха"]));
    });

    [Fact]
    public void StudioFacts_WithoutAnAddress_DropsTheNameLeadAndKeepsTheCount() => InUkrainian(() =>
    {
        Assert.Equal("5 занять цього тижня.", PublicMetaDescriptions.StudioFacts(L, Uk, null, null, 5, null, null));
        Assert.Equal("5 занять цього тижня.", PublicMetaDescriptions.StudioHome(L, Uk, "Простір", null, null, 5, null, null));
    });

    [Fact]
    public void PractitionerFacts_EndsAtTheCity_WhenThereIsNoNearestClass() => InUkrainian(() =>
    {
        var facts = PublicMetaDescriptions.PractitionerFacts(L, Uk, ["Віньяса", "Скрипка"], "Київ", null, null, null);

        Assert.Equal("Віньяса, Скрипка, Київ.", facts);
    });

    [Fact]
    public void PractitionerFacts_KeepsTheDayAndTheTimeAndThePriceOnOneLine() => InUkrainian(() =>
    {
        var facts = PublicMetaDescriptions.PractitionerFacts(L, Uk, ["Віньяса"], "Київ", "сьогодні, 19:00", "Простір Дихання", 30_000);

        Assert.Equal("Віньяса, Київ. Найближче заняття: сьогодні,\u00A019:00, Простір Дихання, 300\u00A0₴.", facts);
    });

    [Fact]
    public void PractitionerFacts_WithNothingKnown_IsNull() => InUkrainian(() =>
        Assert.Null(PublicMetaDescriptions.PractitionerFacts(L, Uk, [], null, null, null, null)));

    [Fact]
    public void StudioHome_NamesUpToThreeDisciplines_AfterTheAddress_OrUnderTheName()
    {
        string[] disciplines = ["Хатха", "Пілатес", "Стретчинг", "Аеройога"];

        Assert.Equal("Синтез — вул. Юрківська, 28, Київ. Хатха, Пілатес, Стретчинг.",
            PublicMetaDescriptions.StudioHome(L, Uk, "Синтез", "вул. Юрківська, 28", "Київ", 0, null, null, disciplines));
        Assert.Equal("Синтез — Хатха, Пілатес, Стретчинг.",
            PublicMetaDescriptions.StudioHome(L, Uk, "Синтез", null, null, 0, null, null, disciplines));
    }
}
