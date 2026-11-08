// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Practitioner;

internal static class SpaceInitials
{
    // The first letters of the first two words that start with a letter: «Студія «Ясень»» → «СЯ».
    public static string Of(string name) =>
        string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => word.FirstOrDefault(char.IsLetter))
            .Where(letter => letter != default)
            .Take(2)).ToUpperInvariant();
}
