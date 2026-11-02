// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Application.Queries;

namespace FlowOS.Web.ContentHub;

public static class ContentReadingTime
{
    private const int WordsPerMinute = 200;

    public static int Minutes(IEnumerable<ContentBlockDto> blocks)
    {
        var words = blocks.Sum(b => CountWords(b.HeadingText) + CountWords(b.Markdown));
        return Math.Max(1, (int)Math.Ceiling(words / (double)WordsPerMinute));
    }

    private static int CountWords(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? 0
            : text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
}
