// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Domain.Aggregates;

internal static class ContentBlockListExtensions
{
    // The database returns the blocks of a page in no order, so «first» is by Order, never by position in the list (#13881).
    internal static string? FirstRichTextMarkdown(this IReadOnlyList<ContentBlock> blocks) =>
        blocks.OrderBy(b => b.Order)
            .Where(b => b.BlockType == BlockType.RichText)
            .Select(b => b.RichText?.Markdown)
            .FirstOrDefault(MarkdownExcerpt.HasText);

    internal static string? FirstImageMediaRef(this IReadOnlyList<ContentBlock> blocks) =>
        blocks.OrderBy(b => b.Order).FirstOrDefault(b => b.BlockType == BlockType.Image)?.Image?.MediaRef;

    // D36-K-C1 / DEC-314: the closing action of a page is its last block, by order, when that block is a Cta.
    internal static bool EndsWithClosingAction(this IReadOnlyList<ContentBlock> blocks) =>
        blocks.Count > 0 && blocks.MaxBy(b => b.Order)!.BlockType == BlockType.Cta;
}
