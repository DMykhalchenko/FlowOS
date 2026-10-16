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
