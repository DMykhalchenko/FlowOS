// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Privacy;

// INV-PRIV-003 / DEC-270 D25-K5 — a number about people is shown without names only from this many of them. ONE constant for every
// aggregate of demand (session requests, interest in disciplines, and whatever reads people as a count next), so the threshold cannot
// drift between two readers. A reader that filters in SQL (`HAVING count >= MinimumGroupSize`) and a caller that re-checks both read it here.
public static class AggregateDisclosure
{
    public const int MinimumGroupSize = 3;

    public static bool IsDisclosable(int people) => people >= MinimumGroupSize;
}
