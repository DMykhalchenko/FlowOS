// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Web.ContentHub;

public sealed class ContentBlockEditorItem
{
    public Guid? ExistingId { get; set; }
    public string BlockType { get; set; } = "RichText";
    public int Order { get; set; }

    public string? HeadingText { get; set; }
    public int HeadingLevel { get; set; } = 2;

    // FlowSelect binds a string; this maps the H1–H4 choice to the int level and back (#2831). An
    // unparseable value falls back to H2, the default heading level.
    public string HeadingLevelText
    {
        get => HeadingLevel.ToString();
        set => HeadingLevel = int.TryParse(value, out var level) ? level : 2;
    }

    public string? Markdown { get; set; }

    public string? CtaLabel { get; set; }
    public string? CtaUrl { get; set; }

    // #4593 — no editor affordance sets this yet (tracked as a follow-up: giving a host a picker to
    // address a tenant fact instead of typing a URL is its own docs/ui-gated UI change). This exists so
    // a CTA already addressing a fact (created by composition, e.g. SyntezStudioFacts) round-trips
    // through an edit of some OTHER block on the same page without being silently flattened back into
    // a literal with a null/empty href.
    public TenantFact? CtaTenantFact { get; set; }

    public string? EmbedUrl { get; set; }
    public string? EmbedCaption { get; set; }

    public string? ImageMediaRef { get; set; }
    public string? ImageAltText { get; set; }
    public string? ImageCaption { get; set; }

    public List<GalleryEditorItem> GalleryItems { get; set; } = [];
}

public sealed class GalleryEditorItem
{
    public string MediaRef { get; set; } = string.Empty;
    public string AltText { get; set; } = string.Empty;
    public string? Caption { get; set; }
}
