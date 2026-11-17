using FlowOS.Web.Localization;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// DEC-412 items 1–5 (owner 2026-11-16): Ukrainian at the root, English under /en/, no /ru/; the URL decides the language of a public page; a page with no English text answers
// /en/<path> with a 301 to the root; hreflang from one builder.
public sealed class PublicLanguageTests
{
    // ─── which pages have an English version ─────────────────────────────────

    [Theory]
    [InlineData("/")]
    [InlineData("/pricing")]
    [InlineData("/privacy")]
    [InlineData("/terms")]
    [InlineData("/offer")]
    [InlineData("/refund-policy")]
    [InlineData("/contacts")]
    [InlineData("/bring-flowos")]
    [InlineData("/feedback")]
    [InlineData("/classes")]
    [InlineData("/classes/kyiv")]
    [InlineData("/classes/kyiv/yoga/podil")]
    public void TheWordsFlowOSWrites_HaveAnEnglishVersion(string path) => Assert.True(PublicLanguage.HasEnglish(path));

    [Theory]
    [InlineData("/s/syntez")]
    [InlineData("/s/syntez/classes")]
    [InlineData("/p/anna")]
    [InlineData("/guides")]
    [InlineData("/guides/yoga-na-podoli")]
    [InlineData("/practitioners")]
    [InlineData("/me/feed")]
    [InlineData("/classesx")]
    [InlineData("/pricing/extra")]
    public void ATextWrittenByASpaceATeacherOrInUkrainianOnly_HasNone(string path) => Assert.False(PublicLanguage.HasEnglish(path));

    // ─── the prefix ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData("/en", true, "/")]
    [InlineData("/en/", true, "/")]
    [InlineData("/en/pricing", true, "/pricing")]
    [InlineData("/en/classes/kyiv/yoga", true, "/classes/kyiv/yoga")]
    [InlineData("/english", false, "/english")]
    [InlineData("/pricing", false, "/pricing")]
    [InlineData("/", false, "/")]
    public void TheEnglishPrefix_IsStrippedOnlyAsAWholeSegment(string path, bool isEnglish, string root)
    {
        Assert.Equal(isEnglish, PublicLanguage.TryStripEnglishPrefix(path, out var rootPath));
        Assert.Equal(root, rootPath);
    }

    [Theory]
    [InlineData("/", "en", "/en")]
    [InlineData("/pricing", "en", "/en/pricing")]
    [InlineData("/pricing/", "en", "/en/pricing")]
    [InlineData("/pricing", "uk", "/pricing")]
    [InlineData("/s/syntez", "en", "/s/syntez")]
    [InlineData("/guides/yoga-na-podoli", "en", "/guides/yoga-na-podoli")]
    public void APathInALanguage_IsTheRootOrTheEnglishOne_AndAPageWithNoEnglishStaysAtTheRoot(string root, string language, string expected) =>
        Assert.Equal(expected, PublicLanguage.PathIn(root, language));

    [Theory]
    [InlineData("/_framework/blazor.web.js", false)]
    [InlineData("/_blazor", false)]
    [InlineData("/culture/set", false)]
    [InlineData("/css/app.css", false)]
    [InlineData("/favicon.ico", false)]
    [InlineData("/pricing", true)]
    [InlineData("/s/syntez", true)]
    public void AnAssetOrAFrameworkEndpoint_IsNotAPage(string path, bool page) => Assert.Equal(page, PublicLanguage.IsPageLike(path));

    [Theory]
    [InlineData("https://flowos.in.ua/en/", "en")]
    [InlineData("https://flowos.in.ua/en", "en")]
    [InlineData("https://flowos.in.ua/", "uk")]
    [InlineData("https://flowos.in.ua/english/", "uk")]
    [InlineData("not a uri", "uk")]
    public void TheLanguageOfARequest_IsReadFromTheBaseAddress(string baseUri, string expected) => Assert.Equal(expected, PublicLanguage.LanguageOf(baseUri));

    // ─── hreflang ────────────────────────────────────────────────────────────

    [Fact]
    public void Alternates_AreUkEnAndXDefaultIsTheUkrainianAddress()
    {
        var alternates = PublicLanguage.Alternates("https://flowos.in.ua/", "/pricing");

        Assert.Equal(
            [("uk", "https://flowos.in.ua/pricing"), ("en", "https://flowos.in.ua/en/pricing"), ("x-default", "https://flowos.in.ua/pricing")],
            alternates);
    }

    [Fact]
    public void TheLandingsAlternates_AreTheRootAndSlashEn() =>
        Assert.Equal(
            [("uk", "https://flowos.in.ua/"), ("en", "https://flowos.in.ua/en"), ("x-default", "https://flowos.in.ua/")],
            PublicLanguage.Alternates("https://flowos.in.ua", "/"));

    [Fact]
    public void APageWithNoEnglishVersion_SaysNothing() => Assert.Empty(PublicLanguage.Alternates("https://flowos.in.ua", "/s/syntez"));

    [Fact]
    public void NoLanguageIsRussian()
    {
        var all = PublicLanguage.EnglishPaths.SelectMany(p => PublicLanguage.Alternates("https://x", p)).Select(a => a.Hreflang).Distinct();

        Assert.DoesNotContain("ru", all);
        Assert.False(PublicLanguage.HasEnglish("/ru/pricing"));
    }

    // ─── the middleware ──────────────────────────────────────────────────────

    private static async Task<(DefaultHttpContext Context, bool Reached)> Run(string path, string query = "")
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Request.QueryString = new QueryString(query);
        var reached = false;
        await new PublicLanguageMiddleware(_ => { reached = true; return Task.CompletedTask; }).InvokeAsync(context);
        return (context, reached);
    }

    [Fact]
    public async Task AnEnglishPage_MovesItsPrefixToThePathBase_AndIsEnglish()
    {
        var (context, reached) = await Run("/en/pricing", "?utm_source=x");

        Assert.True(reached);
        Assert.Equal("/en", context.Request.PathBase.Value);
        Assert.Equal("/pricing", context.Request.Path.Value);
        Assert.Equal("en", context.Items[PublicLanguage.ItemKey]);
    }

    [Fact]
    public async Task TheEnglishLanding_IsThePathBaseAndTheRoot()
    {
        var (context, _) = await Run("/en");

        Assert.Equal("/en", context.Request.PathBase.Value);
        Assert.Equal("/", context.Request.Path.Value);
    }

    [Fact]
    public async Task AUkrainianPageThatHasEnglish_IsUkrainianByItsAddress_NotByACookie()
    {
        var (context, reached) = await Run("/pricing");

        Assert.True(reached);
        Assert.Equal(string.Empty, context.Request.PathBase.Value ?? string.Empty);
        Assert.Equal("uk", context.Items[PublicLanguage.ItemKey]);
    }

    [Theory]
    [InlineData("/en/s/syntez", "/s/syntez")]
    [InlineData("/en/p/anna", "/p/anna")]
    [InlineData("/en/guides/yoga-na-podoli", "/guides/yoga-na-podoli")]
    [InlineData("/en/practitioners", "/practitioners")]
    public async Task APageWithNoEnglishText_AnswersEnglishWith301ToTheRoot_KeepingTheQuery(string path, string root)
    {
        var (context, reached) = await Run(path, "?x=1");

        Assert.False(reached);
        Assert.Equal(StatusCodes.Status301MovedPermanently, context.Response.StatusCode);
        Assert.Equal(root + "?x=1", context.Response.Headers.Location.ToString());
    }

    [Theory]
    [InlineData("/me/feed")]
    [InlineData("/s/syntez")]
    [InlineData("/_framework/blazor.web.js")]
    [InlineData("/culture/set")]
    public async Task EverythingElse_IsLeftAlone_ForTheApplicationsOwnOrderOfCultures(string path)
    {
        var (context, reached) = await Run(path);

        Assert.True(reached);
        Assert.False(context.Items.ContainsKey(PublicLanguage.ItemKey));
        Assert.Equal(path, context.Request.Path.Value);
    }

    [Fact]
    public async Task AnAssetUnderTheEnglishPrefix_IsServedAsItIs()
    {
        var (context, reached) = await Run("/en/css/app.css");

        Assert.True(reached);
        Assert.Equal("/css/app.css", context.Request.Path.Value);
    }

    // ─── the culture provider ────────────────────────────────────────────────

    [Theory]
    [InlineData("en")]
    [InlineData("uk")]
    public async Task TheUrlDecidesTheCulture_WhenThePageHasBothLanguages(string language)
    {
        var context = new DefaultHttpContext();
        context.Items[PublicLanguage.ItemKey] = language;

        var result = await new PublicPathCultureProvider().DetermineProviderCultureResult(context);

        Assert.Equal(language, result!.UICultures.Single().Value);
    }

    [Fact]
    public async Task TheProviderIsSilent_WhereThePageHasNoLanguageOfItsOwn() =>
        Assert.Null(await new PublicPathCultureProvider().DetermineProviderCultureResult(new DefaultHttpContext()));

    [Fact]
    public void TheProviderComesBeforeTheUserSettingAndTheCookie()
    {
        var options = new Microsoft.AspNetCore.Builder.RequestLocalizationOptions();
        LocalizationExtensions.ConfigureRequestLocalization(options);

        var order = options.RequestCultureProviders.Select(p => p.GetType().Name).ToList();

        Assert.True(order.IndexOf(nameof(PublicPathCultureProvider)) < order.IndexOf(nameof(UserSettingRequestCultureProvider)));
        Assert.True(order.IndexOf(nameof(PublicPathCultureProvider)) < order.IndexOf("CookieRequestCultureProvider"));
    }

    // ─── the switcher leads to the same page in the other language ────────────

    [Theory]
    [InlineData("/pricing", "en", "/en/pricing")]
    [InlineData("/en/pricing", "uk", "/pricing")]
    [InlineData("/en/pricing", "en", "/en/pricing")]
    [InlineData("/", "en", "/en")]
    [InlineData("/en", "uk", "/")]
    [InlineData("/classes/kyiv/yoga?day=2", "en", "/en/classes/kyiv/yoga?day=2")]
    [InlineData("/en/classes/kyiv/yoga?day=2", "uk", "/classes/kyiv/yoga?day=2")]
    [InlineData("/s/syntez", "en", "/s/syntez")]
    [InlineData("/me/feed", "en", "/me/feed")]
    [InlineData("//evil.example", "en", "/en")]
    public void TheSwitcher_GoesToTheSamePageInTheOtherLanguage(string returnUrl, string culture, string expected) =>
        Assert.Equal(expected, CultureEndpoints.ResolveReturnUrl(returnUrl, culture));

    [Theory]
    [InlineData("/pricing", "en", "/en/pricing")]
    [InlineData("/", "en", "/en")]
    [InlineData("/#lp-tools", "en", "/en#lp-tools")]
    [InlineData("/pricing?plan=pro#top", "en", "/en/pricing?plan=pro#top")]
    [InlineData("/classes/kyiv/yoga", "en", "/en/classes/kyiv/yoga")]
    [InlineData("/practitioners?intent=learn", "en", "/practitioners?intent=learn")]
    [InlineData("/guides", "en", "/guides")]
    [InlineData("/s/syntez", "en", "/s/syntez")]
    [InlineData("/account/sign-in?mode=register", "en", "/account/sign-in?mode=register")]
    [InlineData("/en/pricing", "en", "/en/pricing")]
    [InlineData("/en", "en", "/en")]
    [InlineData("/english", "en", "/english")]
    [InlineData("//evil.example/pricing", "en", "//evil.example/pricing")]
    [InlineData("https://www.liqpay.ua", "en", "https://www.liqpay.ua")]
    [InlineData("#lp-tools", "en", "#lp-tools")]
    [InlineData("/pricing", "uk", "/pricing")]
    [InlineData("/#lp-tools", "uk", "/#lp-tools")]
    public void ALinkInAPage_GoesToTheEnglishVersionOnlyOnAnEnglishPage_AndOnlyWhenThePageHasOne(string href, string language, string expected) =>
        Assert.Equal(expected, PublicLanguage.HrefIn(href, language));
}
