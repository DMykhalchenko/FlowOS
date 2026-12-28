// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Presentation;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #7634 (D43-H1; boards ShareEmbed, DeskShareEmbed) — «Поділитися й вбудувати»: the link, its QR, the poster and the button's settings, with no
// plan asked. Assertions key on the invariant (English) resx values.
public sealed class SpaceShareSettingsBodyTests : FlowOSTestContext
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private readonly IPosterClient _client = Substitute.For<IPosterClient>();

    public SpaceShareSettingsBodyTests() => Services.AddSingleton(_client);

    private IRenderedComponent<SpaceShareSettingsBody> RenderPage()
    {
        _client.GetAsync(Tenant, Arg.Any<CancellationToken>()).Returns(new PosterSheetModel("Studio", null, "dykhannia", null));
        var cut = Render<SpaceShareSettingsBody>(p => p.Add(x => x.Tenant, Tenant));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=space-share]")));
        return cut;
    }

    [Fact]
    public void TheQr_LeadsToTheSpacePage_WithTheQrMark_AndTheShortLinkIsShown()
    {
        var cut = RenderPage();

        var expected = QrCodeSvg.Encode("http://localhost/s/dykhannia?utm_source=qr&utm_medium=flowos");
        Assert.Equal(expected.PathData, cut.Find(".flow-qr-code path").GetAttribute("d"));
        Assert.Equal("localhost/s/dykhannia", cut.Find("[data-testid=share-short-link]").TextContent);
        Assert.Equal("/settings/poster", cut.Find("[data-testid=share-poster]").GetAttribute("href"));
        Assert.Equal("dykhannia-qr.svg", cut.Find("[data-testid=share-svg]").GetAttribute("download"));
    }

    [Theory]
    [InlineData(0, "link")]
    [InlineData(1, "maps")]
    [InlineData(2, "facebook")]
    [InlineData(3, "instagram")]
    [InlineData(4, "visicom")]
    public void EachCopyKey_CopiesTheAddressWithItsOwnMark(int key, string mark)
    {
        var share = JSInterop.SetupModule(call => call.Arguments.Any(a => a is string s && s.Contains("share", StringComparison.Ordinal)));
        share.Setup<bool>("copyText", _ => true).SetResult(true);
        var cut = RenderPage();

        cut.FindAll(".shr-key")[key].Click();

        cut.WaitForAssertion(() => Assert.Equal(
            $"http://localhost/s/dykhannia?utm_source={mark}&utm_medium=flowos",
            share.Invocations["copyText"].Single().Arguments[0]));
        cut.WaitForAssertion(() => Assert.Equal("Copied", cut.FindAll(".shr-key")[key].TextContent.Trim()));
        cut.WaitForAssertion(() => Assert.Equal("Copy", cut.FindAll(".shr-key")[key].TextContent.Trim()), TimeSpan.FromSeconds(5));
    }
}
