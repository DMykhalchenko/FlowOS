// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Domain.Aggregates;

internal static class ContentBlockListExtensions
{
    internal static string? FirstRichTextMarkdown(this IReadOnlyList<ContentBlock> blocks) =>
        blocks.FirstOrDefault(b => b.BlockType == BlockType.RichText)?.RichText?.Markdown;

    internal static string? FirstImageMediaRef(this IReadOnlyList<ContentBlock> blocks) =>
        blocks.FirstOrDefault(b => b.BlockType == BlockType.Image)?.Image?.MediaRef;
}
