using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.Components.Layout;
using FlowOS.Web.Components.Pages;
using FlowOS.Web.Localization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #10495 (DEC-412 item 3, follow-up of #10494) — the URL decides the language of a public page, so a link inside the English landing that is an absolute Ukrainian path leaves the English
// version: the reader lands on Ukrainian, because no cookie says otherwise. A link to a page that has an English version, rendered under /en/, goes to its /en/ address; a link to a page with none
// (a teacher's directory, a guide, the app) stays as it is. Rendered as the page is served: the layout (header, footer) around the landing, with «Напрями» on.
public sealed class EnglishLandingLinksTests : FlowOSTestContext
{
    private const string DirectionPage = "/classes/kyiv/yoga";

    private sealed class Navigation(string baseUri) : NavigationManager
    {
        private readonly string _baseUri = baseUri;

        public Navigation Started()
        {
            Initialize(_baseUri, _baseUri);
            return this;
        }

        protected override void NavigateToCore(string uri, NavigationOptions options) => Uri = ToAbsoluteUri(uri).ToString();
    }

    private sealed class Links : IClassCatalogueLinks
    {
        public Task<ClassCatalogueLink?> ForSpaceAsync(string spaceSlug, CancellationToken cancellationToken) => Task.FromResult<ClassCatalogueLink?>(null);

        public Task<ClassCatalogueLink?> GuideForSpaceAsync(string spaceSlug, CancellationToken cancellationToken) => Task.FromResult<ClassCatalogueLink?>(null);

        public Task<ClassCatalogueLink?> ForTeacherAsync(string teacherSlug, CancellationToken cancellationToken) => Task.FromResult<ClassCatalogueLink?>(null);

        public Task<ClassCatalogueLink?> ForDirectionAsync(string directionKey, CancellationToken cancellationToken) =>
            Task.FromResult(directionKey == "movement-body" ? new ClassCatalogueLink(DirectionPage, "x") : null);

        public Task<bool> CatalogueExistsAsync(CancellationToken cancellationToken) => Task.FromResult(true);
    }

    private string[] LandingHrefs(string baseUri)
    {
        Services.AddSingleton<NavigationManager>(new Navigation(baseUri).Started());
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.LandingDirections));
        Services.AddScoped<IClassCatalogueLinks>(_ => new Links());
        var authState = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity())));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<LandingLayout>(layout => layout
                .Add(p => p.Body, (RenderFragment)(builder =>
                {
                    builder.OpenComponent<Home>(0);
                    builder.CloseComponent();
                }))));

        return [.. cut.FindAll("a[href]").Select(a => a.GetAttribute("href")!)];
    }

    private static string PathOf(string href) => href.Split('?', '#')[0];

    private static bool IsInternal(string href) => href.StartsWith('/') && !href.StartsWith("//", StringComparison.Ordinal);

    [Fact]
    public void TheEnglishLanding_LinksToNoUkrainianAddress_OfAPageThatHasAnEnglishVersion()
    {
        var hrefs = LandingHrefs("http://localhost/en/");

        var leaving = hrefs.Where(h => IsInternal(h) && !PublicLanguage.TryStripEnglishPrefix(PathOf(h), out _) && PublicLanguage.HasEnglish(PathOf(h))).ToArray();

        Assert.True(leaving.Length == 0, "Links that leave the English version: " + string.Join(", ", leaving));
    }

    // The control: the sweep above passes for any page that rendered no link at all, so name what the English landing must reach under /en/ — the header's way home and section
    // items, the footer's platform and legal pages, the closing card's prices and the direction tile's catalogue page.
    [Fact]
    public void TheEnglishLanding_ReachesTheEnglishVersionOfEveryPageThatHasOne()
    {
        var hrefs = LandingHrefs("http://localhost/en/");

        string[] expected =
        [
            "/en", "/en#lp-role-teacher", "/en#lp-role-space", "/en#lp-role-student", "/en#lp-directions", "/en#lp-tools", "/en#lp-faq-title",
            "/en/pricing", "/en/bring-flowos", "/en/privacy", "/en/terms", "/en/offer", "/en/refund-policy", "/en/contacts", "/en/feedback", "/en" + DirectionPage,
        ];
        Assert.All(expected, e => Assert.Contains(e, hrefs));
    }

    // A page with no English version is not given one: the app, the sign-in, a teacher's directory and a guide keep their address, so no link goes to a page that answers 301 back.
    [Fact]
    public void TheEnglishLanding_KeepsTheAddressOfAPageWithNoEnglishVersion()
    {
        var hrefs = LandingHrefs("http://localhost/en/");

        Assert.Contains("/practitioners?intent=learn", hrefs);
        Assert.Contains("/guides", hrefs);
        Assert.Contains("/account/sign-in?mode=register&intent=teach", hrefs);
        Assert.DoesNotContain(hrefs, h => h.StartsWith("/en/practitioners", StringComparison.Ordinal) || h.StartsWith("/en/guides", StringComparison.Ordinal) || h.StartsWith("/en/account", StringComparison.Ordinal));
    }

    [Fact]
    public void TheUkrainianLanding_KeepsEveryAddressAtTheRoot()
    {
        var hrefs = LandingHrefs("http://localhost/");

        Assert.DoesNotContain(hrefs, h => h == "/en" || h.StartsWith("/en/", StringComparison.Ordinal) || h.StartsWith("/en#", StringComparison.Ordinal));
        Assert.Contains("/pricing", hrefs);
        Assert.Contains("/#lp-tools", hrefs);
        Assert.Contains(DirectionPage, hrefs);
    }
}
