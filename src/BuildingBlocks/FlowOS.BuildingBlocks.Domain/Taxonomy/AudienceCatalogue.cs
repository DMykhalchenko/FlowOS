// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Taxonomy;

// «Для кого» (D49-D6): who a teacher works with and who a class is for — an audience, not a discipline. The keys are the catalogue's
// (taxonomy.json `audiences`). The four sensitive ones (veterans, military families, displaced people, after injury)
// are written only while Release.Scheduling.ConfidentialClass is on (#7673, layer 9, R11): declaring one makes the leader's classes confidential by default, and that rule is dark until the privacy-policy paragraph
// has been through the lawyer (D52-X10 Q7). The day the flag goes, they move to Neutral.
public static class AudienceCatalogue
{
    public static readonly IReadOnlyList<string> Neutral =
    [
        "audience.beginners", "audience.children", "audience.teens", "audience.pregnant", "audience.seniors",
    ];

    public static readonly IReadOnlyList<string> Sensitive =
    [
        "audience.veterans", "audience.military-families", "audience.displaced", "audience.post-injury",
    ];

    // D52-X10 Q1 (owner, 2026-11-23): the classes of a leader who declares one of these, and a class marked with one (owner, 2026-12-13, #7671), are confidential by default — the two of D49-D12, the displaced and the pregnant. «Після поранень» is not among them: that group is
    // covered through its discipline family. A key outside Neutral and Sensitive is never a default.
    public static readonly IReadOnlyList<string> ConfidentialByDefault =
    [
        "audience.veterans", "audience.military-families", "audience.displaced", "audience.pregnant",
    ];

    // The catalogue's own order: the editor and /p read one order.
    public static IEnumerable<string> All => Neutral.Concat(Sensitive);
}
