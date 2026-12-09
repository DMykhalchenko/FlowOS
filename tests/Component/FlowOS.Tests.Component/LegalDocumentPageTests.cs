using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.ContentHub;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// #3540 — registration told every user they were accepting a Terms and a Privacy Policy that existed
/// nowhere in the product. These cover the surface that now serves them.
/// </summary>
public sealed class LegalDocumentPageTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Effective = new(2026, 8, 3, 0, 0, 0, TimeSpan.Zero);

    private readonly FakePublicLegalDocumentClient _client = new();

    public LegalDocumentPageTests()
    {
        Services.AddSingleton<IPublicLegalDocumentClient>(_client);
    }

    private void NavigateTo(string route) =>
        Services.GetRequiredService<NavigationManager>().NavigateTo(route);

    private static PublicLegalDocumentDto Doc(
        LegalDocumentKind kind, string title, string body, int version = 1,
        string? changeSummary = null, IReadOnlyList<PublicLegalVersionDto>? previous = null) =>
        new(kind, "en", title, body, version, Effective, Effective, changeSummary, previous);

    // #7592 (D38-L1, D38-K-L3): the eyebrow «Документ» sits over the title, and no PDF key is drawn.
    [Fact]
    public void TheDocument_HasAnEyebrowOverItsTitle_AndNoPdfKey()
    {
        _client.Document = Doc(LegalDocumentKind.PrivacyPolicy, "Privacy Policy", "## What we collect");
        NavigateTo("/privacy");

        var cut = Render<LegalDocumentPage>();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Document", cut.Find(".legal-eyebrow").TextContent.Trim());
            Assert.Equal("legal-eyebrow", cut.Find("h1").PreviousElementSibling!.ClassName);
            Assert.DoesNotContain("pdf", cut.Markup, StringComparison.OrdinalIgnoreCase);
        });
    }

    // #7534 (D32-L2, boards LegalDesk / LegalDoc): the plate of what this version changes and the line of the versions before it.
    [Fact]
    public void ALaterVersion_ShowsItsSummaryPlate_AndTheEarlierVersionsNewestFirst()
    {
        _client.Document = Doc(LegalDocumentKind.PrivacyPolicy, "Privacy Policy", "## What we collect", version: 4,
            changeSummary: "Telegram added as a second way to get the code.",
            previous: [new PublicLegalVersionDto(3, new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero)), new PublicLegalVersionDto(2, new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero))]);
        NavigateTo("/privacy");

        var cut = Render<LegalDocumentPage>();

        cut.WaitForAssertion(() =>
        {
            var plate = cut.Find("[data-testid='legal-changed']");
            Assert.Equal("New in version 4", plate.QuerySelector(".legal-changed-title")!.TextContent.Trim());
            Assert.Equal("Telegram added as a second way to get the code.", plate.QuerySelector(".legal-changed-text")!.TextContent.Trim());

            var items = cut.FindAll("[data-testid='legal-previous'] .legal-previous-item");
            Assert.Equal(2, items.Count);
            Assert.StartsWith("v3", items[0].TextContent.Trim());
            Assert.StartsWith("v2", items[1].TextContent.Trim());
            Assert.Contains("Previous versions", cut.Find("[data-testid='legal-previous']").TextContent);
        });
    }

    // #7558 (DEC-324, boards PrivacyNext, LegalDeskNext): an announced version — the banner under the version line, its link to the text, and the note.
    [Fact]
    public void AnAnnouncedVersion_DrawsTheBanner_WithItsDateSummaryLinkAndTheNote()
    {
        _client.Document = Doc(LegalDocumentKind.PrivacyPolicy, "Privacy Policy", "## What we collect", version: 3) with
        {
            // Kyiv midnight of 1 November, 22:00 UTC the day before: the banner names the Kyiv day.
            Upcoming = new PublicLegalUpcomingDto(4, new DateTimeOffset(2026, 10, 31, 22, 0, 0, TimeSpan.Zero), "Telegram added."),
        };
        NavigateTo("/privacy");

        var cut = Render<LegalDocumentPage>();

        cut.WaitForAssertion(() =>
        {
            var banner = cut.Find("[data-testid='legal-next']");
            Assert.Contains("Version 4 takes effect on 1 November 2026", banner.TextContent);
            Assert.Contains("What changes: Telegram added.", banner.TextContent);
            Assert.EndsWith("/privacy?version=4", cut.Find("[data-testid='legal-next-link']").GetAttribute("href"));
            Assert.Contains("version 3 applies until", cut.Find(".legal-next-note").TextContent);
        });
        Assert.Null(_client.RequestedVersion);
    }

    // Brushka's review of #11949: a version that took effect at Kyiv midnight is 22:00 UTC the day before; every date on the page, shown and in
    // `datetime`, is the Kyiv day.
    [Fact]
    public void EveryDate_IsTheKyivDay_ShownAndInItsDatetimeAttribute()
    {
        var kyivMidnight = new DateTimeOffset(2026, 12, 21, 22, 0, 0, TimeSpan.Zero);
        _client.Document = new PublicLegalDocumentDto(LegalDocumentKind.TermsOfService, "en", "Terms", "## A", 3, kyivMidnight, kyivMidnight, "Changed.",
            [new PublicLegalVersionDto(2, kyivMidnight.AddMonths(-1))]);
        NavigateTo("/terms");

        var cut = Render<LegalDocumentPage>();

        cut.WaitForAssertion(() => Assert.Equal("2026-12-22", cut.Find(".legal-effective").GetAttribute("datetime")));
        Assert.Contains("22 December 2026", cut.Find(".legal-effective").TextContent);
        var previous = cut.Find(".legal-previous-date time");
        Assert.Equal("2026-11-22", previous.GetAttribute("datetime"));
        Assert.Contains("22 Nov", previous.TextContent);
    }

    [Fact]
    public void WithNothingAnnounced_ThereIsNoBanner()
    {
        _client.Document = Doc(LegalDocumentKind.PrivacyPolicy, "Privacy Policy", "## What we collect", version: 3);
        NavigateTo("/privacy");

        var cut = Render<LegalDocumentPage>();

        cut.WaitForAssertion(() => Assert.Contains("Privacy Policy", cut.Find(".legal-title").TextContent));
        Assert.Empty(cut.FindAll("[data-testid='legal-next']"));
        Assert.Empty(cut.FindAll("[data-testid='legal-not-yet']"));
    }

    // #7558 (boards LegalDocNextOpen, LegalDeskNextOpen): `?version=N` asks for the announced text; it says it is not in force yet and links the version that is.
    [Fact]
    public void TheAnnouncedVersionOpenedByNumber_SaysItIsNotInForceYet_AndLinksTheVersionInForce()
    {
        _client.Document = Doc(LegalDocumentKind.PrivacyPolicy, "Privacy Policy", "## What we collect", version: 4, changeSummary: "Telegram added.",
            previous: [new PublicLegalVersionDto(3, Effective), new PublicLegalVersionDto(2, Effective.AddDays(-90))]) with
        { InForceVersion = 3 };
        NavigateTo("/privacy?version=4");

        var cut = Render<LegalDocumentPage>();

        cut.WaitForAssertion(() =>
        {
            var plate = cut.Find("[data-testid='legal-not-yet']");
            Assert.Contains("This version is not in force yet.", plate.TextContent);
            Assert.Contains("In force — version 3", plate.TextContent);
            Assert.Equal("v3 in force", cut.Find("[data-testid='legal-in-force-link']").TextContent.Trim());
            Assert.Contains("Other versions:", cut.Find("[data-testid='legal-previous']").TextContent);
            Assert.StartsWith("Takes effect on", cut.Find(".legal-effective").TextContent.Trim());
        });
        Assert.Equal(4, _client.RequestedVersion);
        Assert.Empty(cut.FindAll("[data-testid='legal-changed']"));
        Assert.Empty(cut.FindAll("[data-testid='legal-next']"));
    }

    [Fact]
    public void AFirstVersion_DrawsNeitherThePlateNorTheList()
    {
        _client.Document = Doc(LegalDocumentKind.PrivacyPolicy, "Privacy Policy", "## What we collect");
        NavigateTo("/privacy");

        var cut = Render<LegalDocumentPage>();

        cut.WaitForAssertion(() => Assert.Contains("Privacy Policy", cut.Find(".legal-title").TextContent));
        Assert.Empty(cut.FindAll("[data-testid='legal-changed']"));
        Assert.Empty(cut.FindAll("[data-testid='legal-previous']"));
    }

    // The summary is text an operator typed: it is encoded, never read as markup.
    [Fact]
    public void TheSummary_IsEncoded_NotRenderedAsMarkup()
    {
        _client.Document = Doc(LegalDocumentKind.PrivacyPolicy, "Privacy Policy", "## What we collect", version: 2,
            changeSummary: "<img src=x onerror=alert(1)> <b>bold</b>");
        NavigateTo("/privacy");

        var cut = Render<LegalDocumentPage>();

        cut.WaitForAssertion(() =>
        {
            var text = cut.Find(".legal-changed-text");
            Assert.Empty(text.QuerySelectorAll("img, b"));
            Assert.Contains("<img src=x onerror=alert(1)>", text.TextContent);
        });
    }

    [Fact]
    public void ABlankSummary_DrawsNoPlate()
    {
        _client.Document = Doc(LegalDocumentKind.PrivacyPolicy, "Privacy Policy", "## What we collect", version: 2, changeSummary: "   ");
        NavigateTo("/privacy");

        var cut = Render<LegalDocumentPage>();

        cut.WaitForAssertion(() => Assert.Contains("Privacy Policy", cut.Find(".legal-title").TextContent));
        Assert.Empty(cut.FindAll("[data-testid='legal-changed']"));
    }

    [Fact]
    public void Renders_The_Privacy_Policy_At_The_Privacy_Route()
    {
        _client.Document = Doc(LegalDocumentKind.PrivacyPolicy, "Privacy Policy", "## What we collect");
        NavigateTo("/privacy");

        var cut = Render<LegalDocumentPage>();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(LegalDocumentKind.PrivacyPolicy, _client.RequestedKind);
            Assert.Contains("Privacy Policy", cut.Find(".legal-title").TextContent);
            // Markdown is rendered, not shown raw.
            Assert.Contains(">What we collect</h2>", cut.Markup);
            Assert.DoesNotContain("## What we collect", cut.Markup);
        });
    }

    [Fact]
    public void Lists_Each_Section_In_A_Numbered_Contents_That_Links_To_Its_Heading()
    {
        _client.Document = Doc(LegalDocumentKind.TermsOfService, "Terms", "## First part\n\ntext\n\n## Second part\n\ntext");
        NavigateTo("/terms");

        var cut = Render<LegalDocumentPage>();

        cut.WaitForAssertion(() =>
        {
            var rows = cut.FindAll(".legal-toc-row");
            Assert.Equal(2, rows.Count);
            Assert.Equal("1", rows[0].QuerySelector(".legal-toc-num")!.TextContent);
            Assert.Equal("Second part", rows[1].QuerySelector(".legal-toc-text")!.TextContent);
            Assert.Equal("#second-part", rows[1].GetAttribute("href"));
            Assert.NotNull(cut.Find("h2#second-part"));
        });
    }

    [Fact]
    public void Shows_No_Contents_When_The_Document_Has_No_Sections()
    {
        _client.Document = Doc(LegalDocumentKind.TermsOfService, "Terms", "Just a paragraph.");
        NavigateTo("/terms");

        var cut = Render<LegalDocumentPage>();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Just a paragraph.", cut.Markup);
            Assert.Empty(cut.FindAll(".legal-toc"));
        });
    }

    // The route is the only thing that selects the document — get this wrong and /terms silently
    // serves the privacy policy.
    [Fact]
    public void Renders_The_Terms_At_The_Terms_Route()
    {
        _client.Document = Doc(LegalDocumentKind.TermsOfService, "Terms of Service", "Body");
        NavigateTo("/terms");

        var cut = Render<LegalDocumentPage>();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(LegalDocumentKind.TermsOfService, _client.RequestedKind);
            Assert.Contains("Terms of Service", cut.Find(".legal-title").TextContent);
        });
    }

    // Version + effective date are required by canon, not decoration: consent is recorded against a
    // version, so a document rendered without one cannot be what a consent record points at.
    // #4160 — the acquirer-required documents naming FlowOS as seller of the subscription, distinct
    // from TermsOfService (which describes studio-to-client payments).
    [Fact]
    public void Renders_The_Public_Offer_At_The_Offer_Route()
    {
        _client.Document = Doc(LegalDocumentKind.PublicOffer, "Public Offer", "Body");
        NavigateTo("/offer");

        var cut = Render<LegalDocumentPage>();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(LegalDocumentKind.PublicOffer, _client.RequestedKind);
            Assert.Contains("Public Offer", cut.Find(".legal-title").TextContent);
        });
    }

    [Fact]
    public void Renders_The_Refund_Policy_At_The_RefundPolicy_Route()
    {
        _client.Document = Doc(LegalDocumentKind.RefundPolicy, "Refund Policy", "Body");
        NavigateTo("/refund-policy");

        var cut = Render<LegalDocumentPage>();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(LegalDocumentKind.RefundPolicy, _client.RequestedKind);
            Assert.Contains("Refund Policy", cut.Find(".legal-title").TextContent);
        });
    }

    // The offer/refund-policy pair is its own sibling ring, independent from privacy/terms — this
    // pins that /offer does not accidentally fall back to the privacy/terms pairing.
    [Fact]
    public void Links_The_Offer_To_The_Refund_Policy_As_Its_Sibling()
    {
        _client.Document = Doc(LegalDocumentKind.PublicOffer, "Public Offer", "Body");
        NavigateTo("/offer");

        var cut = Render<LegalDocumentPage>();

        cut.WaitForAssertion(() =>
            Assert.Equal("/refund-policy", cut.Find(".legal-switch a").GetAttribute("href")));
    }

    [Fact]
    public void Shows_The_Version_And_Effective_Date()
    {
        _client.Document = Doc(LegalDocumentKind.PrivacyPolicy, "Privacy Policy", "Body", version: 3);
        NavigateTo("/privacy");

        var cut = Render<LegalDocumentPage>();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("3", cut.Find(".legal-version").TextContent);
            Assert.Equal("2026-08-03", cut.Find(".legal-effective").GetAttribute("datetime"));
        });
    }

    [Fact]
    public void Links_To_The_Sibling_Document()
    {
        _client.Document = Doc(LegalDocumentKind.PrivacyPolicy, "Privacy Policy", "Body");
        NavigateTo("/privacy");

        var cut = Render<LegalDocumentPage>();

        cut.WaitForAssertion(() =>
            Assert.Equal("/terms", cut.Find(".legal-switch a").GetAttribute("href")));
    }

    // Both routes bind the SAME component type, so Blazor reuses the instance rather than constructing
    // a new one — which is exactly the path the .legal-switch link takes. Every other test here
    // navigates and then renders fresh, so none of them exercises reuse.
    [Fact]
    public void Switching_To_The_Sibling_Route_Reresolves_The_Document()
    {
        _client.Document = Doc(LegalDocumentKind.PrivacyPolicy, "Privacy Policy", "Body");
        NavigateTo("/privacy");
        var cut = Render<LegalDocumentPage>();
        cut.WaitForAssertion(() => Assert.Contains("Privacy Policy", cut.Find(".legal-title").TextContent));

        _client.Document = Doc(LegalDocumentKind.TermsOfService, "Terms of Service", "Body");
        NavigateTo("/terms");
        // bUnit renders the component directly rather than through the Router, so navigation alone
        // never re-parameterizes it. This is the Router's re-parameterization of the reused instance,
        // which is the behaviour under test.
        cut.Render();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(LegalDocumentKind.TermsOfService, _client.RequestedKind);
            Assert.Contains("Terms of Service", cut.Find(".legal-title").TextContent);
            Assert.Equal("/privacy", cut.Find(".legal-switch a").GetAttribute("href"));
        });
    }

    [Fact]
    public void Shows_An_Unavailable_State_Rather_Than_A_Blank_Page_When_Nothing_Is_Published()
    {
        _client.Document = null;
        NavigateTo("/privacy");

        var cut = Render<LegalDocumentPage>();

        cut.WaitForAssertion(() =>
        {
            var state = cut.Find(".legal-state");
            Assert.Equal("status", state.GetAttribute("role"));
            // The heading still names which document could not be reached.
            Assert.Contains("Privacy Policy", state.TextContent);
            Assert.Equal("/", cut.Find(".legal-state-link").GetAttribute("href"));
        });
    }

    [Fact]
    public void Shows_An_Error_State_When_The_Lookup_Throws()
    {
        _client.Throw = true;
        NavigateTo("/privacy");

        var cut = Render<LegalDocumentPage>();

        cut.WaitForAssertion(() =>
            Assert.Equal("alert", cut.Find(".legal-state").GetAttribute("role")));
    }

    [Fact]
    public void Shows_A_Skeleton_With_AriaBusy_Before_The_Fetch_Resolves()
    {
        _client.Gate = new TaskCompletionSource();
        NavigateTo("/privacy");

        var cut = Render<LegalDocumentPage>();

        Assert.Equal("true", cut.Find(".legal-skeleton").GetAttribute("aria-busy"));

        _client.Gate.SetResult();
    }

    // The stored markdown is attacker-influenced the moment an authoring UI exists, and it is rendered
    // through MarkupString. ContentMarkdown.ToSafeHtml is what stands between those two facts.
    [Fact]
    public void Does_Not_Render_Raw_Html_From_The_Document_Body()
    {
        _client.Document = Doc(
            LegalDocumentKind.PrivacyPolicy, "Privacy Policy", "<script>alert('x')</script>\n\nSafe text");
        NavigateTo("/privacy");

        var cut = Render<LegalDocumentPage>();

        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("<script", cut.Markup, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Safe text", cut.Markup);
        });
    }

    private sealed class FakePublicLegalDocumentClient : IPublicLegalDocumentClient
    {
        public PublicLegalDocumentDto? Document { get; set; }
        public bool Throw { get; set; }
        public TaskCompletionSource? Gate { get; set; }
        public LegalDocumentKind? RequestedKind { get; private set; }

        public int? RequestedVersion { get; private set; }

        public async Task<PublicLegalDocumentDto?> GetPublishedAsync(
            LegalDocumentKind kind, string locale, CancellationToken ct, int? version = null)
        {
            RequestedKind = kind;
            RequestedVersion = version;

            if (Gate is not null)
                await Gate.Task;

            if (Throw)
                throw new InvalidOperationException("lookup failed");

            return Document;
        }
    }
}
