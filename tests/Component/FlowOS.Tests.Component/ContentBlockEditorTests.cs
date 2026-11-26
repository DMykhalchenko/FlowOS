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

    // D52-M2 (#9665, layer 5): the page preview learns of every edit — typed text, added and removed blocks — through BlocksChanged, and it learns AFTER the
    // block holds the new value (the blocks are changed in place, so a host that reads them in the callback must see the edit).
    [Fact]
    public void ContentBlockEditor_BlocksChanged_FiresAfterTheEdit_AndOnAdd()
    {
        var blocks = new List<ContentBlockEditorItem> { new() { BlockType = "RichText", Order = 1 } };
        var seen = new List<string?>();

        var cut = Render<ContentBlockEditor>(p => p
            .Add(x => x.Blocks, blocks)
            .Add(x => x.BlocksChanged, () => seen.Add(blocks[0].Markdown)));

        cut.Find("textarea").Change("Привіт");

        Assert.Equal("Привіт", blocks[0].Markdown);
        Assert.True(seen.Contains("Привіт"), "seen: [" + string.Join("; ", seen.Select(x => x ?? "<null>")) + "]");

        var before = seen.Count;
        cut.Find(".cbe-add-row .flow-button-secondary").Click();
        cut.WaitForAssertion(() => Assert.True(seen.Count > before));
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
        // The three bar controls are icon-only buttons: each is named on the BUTTON, in words, and its icon is hidden (D33-I5).
        var buttons = cut.FindAll(".cbe-block-bar .flow-button");
        Assert.Equal(6, buttons.Count);
        Assert.Equal(["Move block up", "Move block down", "Delete block"], buttons.Take(3).Select(x => x.GetAttribute("aria-label")));
        Assert.All(cut.FindAll(".cbe-block-bar .flow-button svg"), i => Assert.Equal("true", i.GetAttribute("aria-hidden")));
        Assert.All(cut.FindAll(".cbe-block-bar .flow-button svg"), i => Assert.Null(i.GetAttribute("aria-label")));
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
        // TS-001 (#5848) — the block-type picker is now an OptionPicker, whose visible label IS its
        // accessible name (no aria-label passthrough), matching FlowSelect's own prior convention.
        Assert.Equal("Block type", cut.Find(".cbe-add-type .op-label").TextContent.Trim());

        // The add-row type options use the humanized, localized block-type labels (#2023). 6 options
        // resolves OptionPicker's Auto mode to Inline, so they render as chips up front.
        Assert.Contains("Call to action", cut.Find(".cbe-add-type").TextContent);
    }

    [Fact]
    // TS-001 (#5848) — the heading-level picker is an OptionPicker bound to the int level through the
    // HeadingLevelText string proxy; H1–H4 are structural labels, not localized copy. 4 options resolves
    // Auto to Inline.
    public void ContentBlockEditor_HeadingLevel_UsesOptionPicker()
    {
        var blocks = new List<ContentBlockEditorItem>
        {
            new() { BlockType = "Heading", Order = 1, HeadingText = "Intro", HeadingLevel = 3 },
        };

        var cut = Render<ContentBlockEditor>(p => p.Add(x => x.Blocks, blocks));

        Assert.Equal("Heading level", cut.Find(".cbe-level .op-label").TextContent.Trim());
        // The proxy round-trips the int level onto the string-bound picker — H3 is the selected chip.
        Assert.Equal("H3", cut.Find(".cbe-level .opt-chip--sel").TextContent.Trim());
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

        // Remove the first block (the ghost «−» key in each block bar)
        cut.FindAll(".cbe-block-bar .cbe-remove")[0].Click();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cbe-block").Count));
        Assert.Equal(2, blocks.Count);
        Assert.Equal(1, blocks[0].Order);
        Assert.Equal(2, blocks[1].Order);
    }
}
