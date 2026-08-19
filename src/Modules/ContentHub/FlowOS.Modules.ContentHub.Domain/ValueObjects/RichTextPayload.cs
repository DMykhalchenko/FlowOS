// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.ContentHub.Domain.ValueObjects;

public readonly record struct RichTextPayload
{
    public const int MaxLength = 50_000;

    public string Markdown { get; }

    public RichTextPayload(string markdown)
    {
        var text = markdown ?? string.Empty;
        if (text.Length > MaxLength)
            throw new InvalidOperationException("content.block.text_too_long");
        Markdown = text;
    }
}
