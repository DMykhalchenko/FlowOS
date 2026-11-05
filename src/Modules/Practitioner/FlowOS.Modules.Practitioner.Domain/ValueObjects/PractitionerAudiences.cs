// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.ValueObjects;

// «Для кого» (D49-D6): who a teacher works with — an audience, not a discipline. The keys are the catalogue's
// (taxonomy.json `audiences`). The four sensitive ones (veterans, military families, displaced people, after injury)
// are not written until the privacy review of DEC-354 is recorded: the day it is, they move to Neutral.
public static class PractitionerAudiences
{
    public static readonly IReadOnlyList<string> Neutral =
    [
        "audience.beginners", "audience.children", "audience.teens", "audience.pregnant", "audience.seniors",
    ];

    public static readonly IReadOnlyList<string> Sensitive =
    [
        "audience.veterans", "audience.military-families", "audience.displaced", "audience.post-injury",
    ];
}
