using FlowOS.Web.Components.Layout;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// #8389 — the Contacts, DataDeletion and LegalDoc boards open with «‹ Назад» and the wordmark and carry
// none of LandingLayout's site strip (nav chip, language, theme, sign-in key).
public sealed class DocumentLayoutTests : FlowOSTestContext
{
    [Fact]
    public void RendersBackLinkAndWordmark_WithoutTheSiteStrip()
    {
        var cut = Render<DocumentLayout>(p => p.Add(l => l.Body, (RenderFragment)(b => b.AddMarkupContent(0, "<p id=\"x\">doc</p>"))));

        Assert.Single(cut.FindAll("a.doc-back[href='/']"));
        Assert.Single(cut.FindAll("a.doc-brand[href='/']"));
        Assert.Single(cut.FindAll("main.doc-body #x"));
        Assert.Empty(cut.FindAll(".lp-nav"));
        Assert.Empty(cut.FindAll(".lp-nav-key"));
    }
}
