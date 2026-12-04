// SPDX-License-Identifier: Apache-2.0
using FlowOS.Media;

namespace FlowOS.Web.Media;

/// <summary>Which listed <c>p.</c> files are orphans: a person-scope key, older than the cutoff, that no row names.</summary>
public sealed record PlatformMediaOrphanPlan(
    int TooRecent,
    int Unrecognised,
    int Referenced,
    IReadOnlyDictionary<string, int> ReferencedBy,
    IReadOnlyList<PlatformMediaOrphan> Orphans)
{
    public static PlatformMediaOrphanPlan Of(
        IReadOnlyList<StoredMediaAsset> stored, IReadOnlyDictionary<string, string> referenced, DateTimeOffset cutoff)
    {
        int tooRecent = 0, unrecognised = 0, kept = 0;
        var referencedBy = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var orphans = new List<PlatformMediaOrphan>();
        foreach (var asset in stored)
        {
            var key = asset.Reference.Key;
            if (!MediaScope.TryFromKey(key, out var scope) || scope.Kind != MediaOwnerKind.Platform)
            {
                unrecognised++;
                continue;
            }

            if (referenced.TryGetValue(key.ToLowerInvariant(), out var where))
            {
                kept++;
                referencedBy[where] = referencedBy.GetValueOrDefault(where) + 1;
                continue;
            }

            if (asset.LastModified > cutoff)
            {
                tooRecent++;
                continue;
            }

            orphans.Add(new PlatformMediaOrphan(key, scope.OwnerId, asset.LastModified));
        }

        return new PlatformMediaOrphanPlan(tooRecent, unrecognised, kept, referencedBy, orphans);
    }
}

public sealed record PlatformMediaOrphan(string Key, Guid OwnerId, DateTimeOffset LastModified);

public sealed record PlatformMediaOrphanReport(
    int Listed,
    int TooRecent,
    int Unrecognised,
    int Referenced,
    IReadOnlyDictionary<string, int> ReferencedBy,
    IReadOnlyList<PlatformMediaOrphan> Orphans,
    bool Deleting,
    int Deleted);
