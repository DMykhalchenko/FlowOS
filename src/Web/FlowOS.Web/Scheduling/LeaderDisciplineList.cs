// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Scheduling;

// #7669 (D49-D8) — the disciplines the leader of a part teaches, as the part sheet offers them. Names null = the person's list is not known (no leader named yet, or one with no account),
// so the whole taxonomy is offered; CanAdd = «+ інша» adds to the signed-in person's own profile, never to a colleague's.
public sealed record LeaderDisciplineList(IReadOnlyList<string>? Names, bool CanAdd)
{
    public static readonly LeaderDisciplineList Unknown = new(null, false);
}
