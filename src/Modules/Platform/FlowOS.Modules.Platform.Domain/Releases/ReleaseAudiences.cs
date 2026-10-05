// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Releases;

// The audiences a changelog entry can address, as the lower-case names the changelog file and the `audience:*`
// labels use. Strings, not an enum: ReleaseNotePublished is serialised into the outbox, where an ordinal would
// silently relabel old rows if the set ever grew in the middle.
public static class ReleaseAudiences
{
    public const string Practitioner = "practitioner";
    public const string Studio = "studio";
    public const string Client = "client";

    public static readonly IReadOnlyList<string> All = [Practitioner, Studio, Client];

    public static bool IsKnown(string audience) => All.Contains(audience, StringComparer.Ordinal);
}
