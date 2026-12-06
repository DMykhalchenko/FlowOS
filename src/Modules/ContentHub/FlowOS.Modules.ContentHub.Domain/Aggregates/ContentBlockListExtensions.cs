// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Domain.Aggregates;

internal static class ContentBlockListExtensions
{
    internal static string? FirstRichTextMarkdown(this IReadOnlyList<ContentBlock> blocks) =>
        blocks.FirstOrDefault(b => b.BlockType == BlockType.RichText)?.RichText?.Markdown;

    internal static string? FirstImageMediaRef(this IReadOnlyList<ContentBlock> blocks) =>
        blocks.FirstOrDefault(b => b.BlockType == BlockType.Image)?.Image?.MediaRef;

    // D36-K-C1 / DEC-314: the closing action of a page is its last block, by order, when that block is a Cta.
    internal static bool EndsWithClosingAction(this IReadOnlyList<ContentBlock> blocks) =>
        blocks.Count > 0 && blocks.MaxBy(b => b.Order)!.BlockType == BlockType.Cta;
}
