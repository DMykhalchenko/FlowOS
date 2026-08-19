// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.ContentHub.Domain.ValueObjects;

public readonly record struct HeadingPayload
{
    public string Text { get; }
    public int Level { get; }

    public HeadingPayload(string text, int level)
    {
        if (level < 1 || level > 6)
            throw new InvalidOperationException("content.block.invalid_heading_level");
        Text = text ?? string.Empty;
        Level = level;
    }
}
