// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Seeding;

// FlowOS#11048 — whose point of view a stand state is walked from. «Stand» is a state that serves a verification pass or a capture rather than one person's day.
internal enum StandRole
{
    Host = 0,
    Teacher = 1,
    Student = 2,
    Stand = 3,
}

// A named state of the stand: what a person walks to check one thing, and the data it needs. It lists the scenarios that provide the data, and the spaces and accounts those scenarios own —
// declared by reference to the scenarios' own constants, so a rename cannot leave the catalogue behind. A state whose data does not exist yet has no scenarios and says which layer of
// FlowOS#11048 builds it (PendingLayer), so «declared» and «available» are never the same word.
internal sealed record StandState(
    string Name,
    StandRole Role,
    string Summary,
    IReadOnlyList<string> Scenarios,
    IReadOnlyList<string> Spaces,
    IReadOnlyList<string> Accounts,
    IReadOnlyList<string> AccountDomains,
    int? PendingLayer = null)
{
    public bool HasData => Scenarios.Count > 0;
}
