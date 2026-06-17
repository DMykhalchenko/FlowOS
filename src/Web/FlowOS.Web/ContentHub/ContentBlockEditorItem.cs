namespace FlowOS.Web.ContentHub;

public sealed class ContentBlockEditorItem
{
    public Guid? ExistingId { get; set; }
    public string BlockType { get; set; } = "RichText";
    public int Order { get; set; }

    public string? HeadingText { get; set; }
    public int HeadingLevel { get; set; } = 2;

    public string? Markdown { get; set; }

    public string? CtaLabel { get; set; }
    public string? CtaUrl { get; set; }

    public string? EmbedUrl { get; set; }
    public string? EmbedCaption { get; set; }
}
