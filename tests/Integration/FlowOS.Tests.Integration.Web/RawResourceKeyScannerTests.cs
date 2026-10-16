using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #7784 — the scanner's own controls. These need no container: a check that has never said «yes» cannot be trusted to say «no».
public sealed class RawResourceKeyScannerTests
{
    [Fact]
    public void ARawKeyInVisibleText_IsFound()
        => Assert.Equal(["EditContent.Blocks"], RawResourceKeyScanner.Find("<main><h1>Title</h1><label>EditContent.Blocks</label></main>"));

    [Fact]
    public void ARawKeyInAnAccessibleName_IsFound()
        => Assert.Equal(["PublicHeader.SkipToContent"], RawResourceKeyScanner.Find("""<a href="#x" aria-label="PublicHeader.SkipToContent">Go</a>"""));

    [Fact]
    public void ADeepKey_IsFoundWhole()
        => Assert.Equal(["Home.Hero.Title"], RawResourceKeyScanner.Find("<p>Home.Hero.Title</p>"));

    [Theory]
    [InlineData("<p>Visit FlowOS.in.ua today</p>")]
    [InlineData("<p>Built on Node.js and ASP.NET</p>")]
    [InlineData("<p>Write to team@flowos.in.ua</p>")]
    [InlineData("""<a href="/Pages.Home">go</a>""")]
    [InlineData("<script>var a = 'Home.Hero';</script><p>fine</p>")]
    [InlineData("<style>.Home.Hero { color: red }</style><p>fine</p>")]
    [InlineData("<!-- Home.Hero --><p>fine</p>")]
    [InlineData("<p>Ціна: 1.500,00 грн. Далі.Наступне</p>")]
    public void ThingsThatAreNotKeys_AreLeftAlone(string html)
        => Assert.Empty(RawResourceKeyScanner.Find(html));

    [Fact]
    public void AKeyIsReportedOnce_HoweverManyTimesItAppears()
        => Assert.Equal(["Home.Hero"], RawResourceKeyScanner.Find("<p>Home.Hero</p><p>Home.Hero</p><i title=\"Home.Hero\"></i>"));
}

// #7821 — the widened scanner: the attributes a screen reader reads, the <title>, the metas, and the three detectors. Each
// «yes» below is the control for the sweep's «no».
public sealed class RawResourceKeyScannerDetectorTests
{
    private static readonly ResourceKeyCatalog Catalog = new(
        ["NameRequired", "Email.privacy.export_ready.Cta", "Audit.Action.platform.tenants.settings_update", "Home.Hero.Title"]);

    private static IReadOnlyList<KeyFinding> Scan(string html) => RawResourceKeyScanner.Scan(html, Catalog);

    // The resx-name detector: the only one that sees a key with no dot, and one with lowercase parts.
    [Theory]
    [InlineData("<p>NameRequired</p>", "NameRequired")]
    [InlineData("<span>Email.privacy.export_ready.Cta</span>", "Email.privacy.export_ready.Cta")]
    [InlineData("<td>Audit.Action.platform.tenants.settings_update</td>", "Audit.Action.platform.tenants.settings_update")]
    public void AKeyTheResxHolds_IsFound_ByName(string html, string token)
    {
        var finding = Assert.Single(Scan(html));
        Assert.Equal(token, finding.Token);
        Assert.Equal("resx name", finding.Detector);
    }

    [Fact]
    public void WithoutACatalog_TheExactDetectorDoesNotRun()
        => Assert.Empty(RawResourceKeyScanner.Scan("<p>NameRequired</p>", catalog: null));

    // The domain-code shape — the class of #7759 and of «payment.order_id_exists», which the Pascal shape cannot see.
    [Theory]
    [InlineData("schedule.slot_already_started")]
    [InlineData("payment.order_id_exists")]
    [InlineData("booking.class_is_full")]
    public void ADomainCodeNobodyLocalized_IsFound_ByShape(string code)
    {
        var finding = Assert.Single(Scan($"<div class=\"err\">{code}</div>"));
        Assert.Equal(code, finding.Token);
        Assert.Equal("domain-code shape", finding.Detector);
    }

    [Theory]
    [InlineData("<p>Open my_file.pdf today</p>")]
    [InlineData("<p>See flowos.in.ua and example.com</p>")]
    [InlineData("<p>Write john_doe@example.com</p>")]
    [InlineData("<p>Version 1.2_beta</p>")]
    [InlineData("<p>snake_case_word and a lone_underscore</p>")]
    public void ThingsThatAreNotDomainCodes_AreLeftAlone(string html)
        => Assert.Empty(Scan(html));

    // Where a key is read: every attribute a person or a screen reader meets, the button's value, the metas, the <title>.
    [Theory]
    [InlineData("""<a href="/x" aria-description="Home.Hero.Title">go</a>""", "<a aria-description>")]
    [InlineData("""<input placeholder="Home.Hero.Title">""", "<input placeholder>")]
    [InlineData("""<img src="/a.png" alt="Home.Hero.Title">""", "<img alt>")]
    [InlineData("""<button title="Home.Hero.Title">x</button>""", "<button title>")]
    [InlineData("""<input type="submit" value="Home.Hero.Title">""", "<input value>")]
    [InlineData("""<button value="Home.Hero.Title">x</button>""", "<button value>")]
    [InlineData("""<meta name="description" content="Home.Hero.Title">""", "<meta description>")]
    [InlineData("""<meta property="og:title" content="Home.Hero.Title">""", "<meta og:title>")]
    [InlineData("<head><title>Home.Hero.Title</title></head>", "<title>")]
    public void AKey_IsFound_WhereAPersonReadsIt(string html, string where)
    {
        var finding = Assert.Single(Scan(html));
        Assert.Equal("Home.Hero.Title", finding.Token);
        Assert.Equal(where, finding.Where);
    }

    [Theory]
    [InlineData("""<input type="text" value="Home.Hero.Title">""")]
    [InlineData("""<meta name="viewport" content="Home.Hero.Title">""")]
    [InlineData("""<meta name="csrf-token" content="Home.Hero.Title">""")]
    [InlineData("""<a href="Home.Hero.Title" data-label="Home.Hero.Title">x</a>""")]
    [InlineData("<template><p>Home.Hero.Title</p></template><p>fine</p>")]
    [InlineData("<noscript><!-- Home.Hero.Title --></noscript><p>fine</p>")]
    public void WhatAPersonDoesNotRead_IsNotLookedAt(string html)
        => Assert.Empty(Scan(html));

    [Fact]
    public void AFinding_SaysTheTagTheTokenAndTheWordsAroundIt()
    {
        var finding = Assert.Single(Scan("<section><h2>Welcome to the studio, here is Home.Hero.Title and some more words after it</h2></section>"));
        Assert.Equal("text in <h2>", finding.Where);
        Assert.Contains("here is Home.Hero.Title and", finding.Context, StringComparison.Ordinal);
        Assert.True(finding.Context.Length <= 40 + "Home.Hero.Title".Length + 40);
    }

    [Fact]
    public void TheSameKeyInTwoPlaces_IsTwoFindings_NotOne()
        => Assert.Equal(2, Scan("""<p>Home.Hero.Title</p><i title="Home.Hero.Title"></i>""").Count);

    // The exact detector would read a page that prints an ordinary word as text if a key were named that word; none is, and the
    // day one is added this fails and names it.
    [Fact]
    public void NoResxKeyIsAnOrdinaryWord()
        => Assert.Empty(ResourceKeyCatalog.LoadFromRepository().SingleWordNames());

    [Fact]
    public void TheCatalog_ReadsTheRepositorysResxFiles()
    {
        var catalog = ResourceKeyCatalog.LoadFromRepository();
        Assert.True(catalog.Count > 1000, $"read {catalog.Count} names");
        Assert.True(catalog.Contains("NameRequired"), "an undotted validation key must be in the catalog");
    }
}
