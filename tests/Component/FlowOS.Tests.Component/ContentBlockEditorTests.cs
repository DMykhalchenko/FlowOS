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
