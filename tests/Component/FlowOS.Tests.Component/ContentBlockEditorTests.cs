using FlowOS.Web.Components.Shared;
using FlowOS.Web.ContentHub;

namespace FlowOS.Tests.Component;

public sealed class ContentBlockEditorTests : FlowOSTestContext
{
    [Fact]
    public void ContentBlockEditor_RendersBlocks_InOrder()
    {
        var blocks = new List<ContentBlockEditorItem>
        {
            new() { BlockType = "RichText", Order = 2, Markdown = "Body text" },
            new() { BlockType = "Heading",  Order = 1, HeadingText = "Introduction", HeadingLevel = 2 }
        };

        var cut = Render<ContentBlockEditor>(p => p.Add(x => x.Blocks, blocks));

        var blockDivs = cut.FindAll(".cbe-block");
        Assert.Equal(2, blockDivs.Count);

        // First rendered block (order=1) is Heading
        Assert.Equal("Heading", blockDivs[0].GetAttribute("data-block-type"));
        Assert.Equal("1", blockDivs[0].GetAttribute("data-order"));

        // Second rendered block (order=2) is RichText
        Assert.Equal("RichText", blockDivs[1].GetAttribute("data-block-type"));
        Assert.Equal("2", blockDivs[1].GetAttribute("data-order"));
    }

    [Fact]
    public void ContentBlockEditor_AddBlock_AppendAtEnd()
    {
        var blocks = new List<ContentBlockEditorItem>
        {
            new() { BlockType = "RichText", Order = 1, Markdown = "Existing" }
        };

        var cut = Render<ContentBlockEditor>(p => p.Add(x => x.Blocks, blocks));

        Assert.Single(cut.FindAll(".cbe-block"));

        cut.Find(".cbe-add-row .flow-button-secondary").Click();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cbe-block").Count));
        Assert.Equal(2, blocks.Count);
        Assert.Equal(2, blocks[1].Order);
    }

    [Fact]
    public void ContentBlockEditor_ReorderAndRemove_UseFlowIcons_NotRawGlyphs()
    {
        var blocks = new List<ContentBlockEditorItem>
        {
            new() { BlockType = "RichText", Order = 1, Markdown = "First" },
            new() { BlockType = "RichText", Order = 2, Markdown = "Second" }
        };

        var cut = Render<ContentBlockEditor>(p => p.Add(x => x.Blocks, blocks));

        // No raw glyph controls remain anywhere in the markup.
        Assert.DoesNotContain('↑', cut.Markup);
        Assert.DoesNotContain('↓', cut.Markup);
        Assert.DoesNotContain('✕', cut.Markup);

        // The reorder/remove controls route through FlowIcon (semantic svg icons).
        var barIcons = cut.FindAll(".cbe-block-bar .flow-button svg");
        var labels = barIcons.Select(i => i.GetAttribute("aria-label")).ToList();
        Assert.Contains("chevron-up", labels);
        Assert.Contains("chevron-down", labels);
        Assert.Contains("remove", labels);
    }

    [Fact]
    public void ContentBlockEditor_FieldLabels_ResolveFromLocalization()
    {
        var blocks = new List<ContentBlockEditorItem>
        {
            new() { BlockType = "Cta", Order = 1 },
            new() { BlockType = "Image", Order = 2 }
        };

        var cut = Render<ContentBlockEditor>(p => p.Add(x => x.Blocks, blocks));

        // Localized placeholders resolve to resx values (a missing key would render the raw key).
        Assert.DoesNotContain("ContentBlockEditor.", cut.Markup);
        Assert.Equal("Button label", cut.Find("input[name^='block-cta-label']").GetAttribute("placeholder"));
        Assert.Equal("Media ref (e.g. p.abc.def)", cut.Find("input[name^='block-img-ref']").GetAttribute("placeholder"));
        // #2831 — the block-type picker is now a FlowSelect (§2), whose visible label IS its accessible
        // name (FlowSelect has no aria-label passthrough), replacing the old raw <select>'s sr-only label.
        Assert.Equal("Block type", cut.Find(".cbe-add-type .fs-label").TextContent.Trim());

        // The add-row type options use the humanized, localized block-type labels (#2023).
        Assert.Contains("Call to action", cut.Find("#cbe-add-type").TextContent);
    }

    [Fact]
    // #2831 — the heading-level picker is a FlowSelect (§2) bound to the int level through the
    // HeadingLevelText string proxy; H1–H4 are structural labels, not localized copy.
    public void ContentBlockEditor_HeadingLevel_UsesFlowSelect()
    {
        var blocks = new List<ContentBlockEditorItem>
        {
            new() { BlockType = "Heading", Order = 1, HeadingText = "Intro", HeadingLevel = 3 },
        };

        var cut = Render<ContentBlockEditor>(p => p.Add(x => x.Blocks, blocks));

        var levelSelect = cut.Find("#cbe-level-1");
        Assert.Contains("flow-select", levelSelect.GetAttribute("class"));
        Assert.Equal("Heading level", cut.Find(".cbe-level .fs-label").TextContent.Trim());
        // The proxy round-trips the int level onto the string-bound select — H3 is the selected option.
        Assert.Equal("3", cut.Find("#cbe-level-1 option[selected]").GetAttribute("value"));
        Assert.Contains("H3", levelSelect.TextContent);
    }

    [Fact]
    public void ContentBlockEditor_RemoveBlock_ReindexesOrder()
    {
        var blocks = new List<ContentBlockEditorItem>
        {
            new() { BlockType = "RichText", Order = 1, Markdown = "First" },
            new() { BlockType = "RichText", Order = 2, Markdown = "Second" },
            new() { BlockType = "RichText", Order = 3, Markdown = "Third" }
        };

        var cut = Render<ContentBlockEditor>(p => p.Add(x => x.Blocks, blocks));

        // Remove the first block (FlowButton destructive in each block bar)
        cut.FindAll(".cbe-block-bar .flow-button-destructive")[0].Click();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cbe-block").Count));
        Assert.Equal(2, blocks.Count);
        Assert.Equal(1, blocks[0].Order);
        Assert.Equal(2, blocks[1].Order);
    }
}
