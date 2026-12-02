// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Pages.Settings;
using FlowOS.Web.Presentation;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FlowOS.Tests.Component;

// #7632 (D52-X54; boards PosterSheet, PosterSheetLogo, PosterSheetLongName, Poster) — the owner's A5 poster page: the sheet carries the
// space's mark, name and line, a code that leads to /s/{slug} with the QR entry-point mark, the short link, and «Друкувати» opens the
// browser's print through the module. Assertions key on the invariant (English) resx values, as the peer settings tests do.
public sealed class PosterPageTests : FlowOSTestContext
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private readonly IPosterClient _client = Substitute.For<IPosterClient>();

    public PosterPageTests()
    {
        Services.AddSingleton(_client);
        this.AddAuthorization().SetAuthorized("owner@example.com").SetClaims(new Claim("tenant_id", Tenant.Value.ToString()));
    }

    private IRenderedComponent<PosterPage> RenderPage(PosterSheetModel? model)
    {
        _client.GetAsync(Tenant, Arg.Any<CancellationToken>()).Returns(model);
        var cut = Render<PosterPage>();
        cut.WaitForAssertion(() => Assert.True(
            cut.FindAll("[data-testid=poster-sheet]").Count + cut.FindAll("[data-testid=poster-unavailable]").Count == 1));
        return cut;
    }

    private static PosterSheetModel Space(string name = "Простір Дихання", string? logo = null) =>
        new(name, logo, "dykhannia", "Хатха · Віньяса · Пілатес · Поділ, Київ");

    [Fact]
    public void TheCode_LeadsToTheSpacePage_WithTheQrEntryPointMark()
    {
        var cut = RenderPage(Space());

        var qr = cut.Find("[data-testid=poster-qr]");
        Assert.EndsWith("/s/dykhannia?utm_source=qr&utm_medium=flowos", qr.GetAttribute("data-href"));
        var expected = QrCodeSvg.Encode(qr.GetAttribute("data-href")!);
        Assert.Equal(expected.PathData, cut.Find("[data-testid=poster-qr] path").GetAttribute("d"));
        Assert.Equal($"0 0 {expected.ViewBoxSize} {expected.ViewBoxSize}", qr.GetAttribute("viewBox"));
    }

    [Fact]
    public void TheShortLink_IsTheAddressWithoutSchemeAndMarks_OnTheSheetAndInTheFacts()
    {
        var cut = RenderPage(Space());

        Assert.Equal("localhost/s/dykhannia", cut.Find("[data-testid=poster-link]").TextContent);
        Assert.Equal("localhost/s/dykhannia", cut.Find("[data-testid=poster-leads-to]").TextContent);
    }

    [Fact]
    public void WithoutALogo_TheSheetDrawsTheInitials()
    {
        var cut = RenderPage(Space());

        Assert.Equal("ПД", cut.Find("[data-testid=poster-initials]").TextContent);
        Assert.Empty(cut.FindAll("[data-testid=poster-logo]"));
        Assert.Equal("Простір Дихання", cut.Find("[data-testid=poster-name]").TextContent);
        Assert.Equal("Хатха · Віньяса · Пілатес · Поділ, Київ", cut.Find("[data-testid=poster-line]").TextContent);
    }

    [Fact]
    public void WithALogo_TheLogoTakesThePlaceOfTheInitials()
    {
        var cut = RenderPage(Space(logo: "abc123"));

        Assert.Equal("/media/abc123", cut.Find("[data-testid=poster-logo] img").GetAttribute("src"));
        Assert.Empty(cut.FindAll("[data-testid=poster-initials]"));
    }

    [Fact]
    public void ALongName_IsSetSmallerAndClamped_AShortOneIsNot()
    {
        var shortName = RenderPage(Space());
        Assert.DoesNotContain("pst-name--long", shortName.Find("[data-testid=poster-name]").ClassList);

        var longName = RenderPage(Space("Студія руху й дихання «Глибокий подих» на Подолі"));
        Assert.Contains("pst-name--long", longName.Find("[data-testid=poster-name]").ClassList);
    }

    [Fact]
    public void Print_OpensTheBrowserPrintThroughTheModule()
    {
        var module = JSInterop.SetupModule(i => i.Arguments.Count > 0 && i.Arguments[0] is string path && path.StartsWith("./js/poster-print.js", StringComparison.Ordinal));
        module.SetupVoid("printSheet").SetVoidResult();
        var cut = RenderPage(Space());

        cut.Find("[data-testid=poster-print]").Click();

        module.VerifyInvoke("printSheet");
    }

    [Fact]
    public void ASpaceWithNoPage_ShowsThatThePosterIsNotAvailable_AndNoSheet()
    {
        var cut = RenderPage(null);

        Assert.Empty(cut.FindAll("[data-testid=poster-sheet]"));
        Assert.Empty(cut.FindAll("[data-testid=poster-print]"));
    }

    [Fact]
    public void AFailedRead_ShowsThatThePosterIsNotAvailable()
    {
        _client.GetAsync(Tenant, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("db down"));
        var cut = Render<PosterPage>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=poster-unavailable]")));
    }
}
