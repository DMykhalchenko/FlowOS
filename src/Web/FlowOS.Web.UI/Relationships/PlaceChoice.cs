// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Relationships;

/// <summary>One place as a chip or a row: the slug a request stores, the name a person reads, and the other names they may type.</summary>
public sealed record PlaceChoice(string Slug, string Name, IReadOnlyList<string> OtherNames)
{
    public bool Answers(string typed) =>
        Name.Contains(typed, StringComparison.CurrentCultureIgnoreCase) || OtherNames.Any(n => n.Contains(typed, StringComparison.CurrentCultureIgnoreCase));
}
