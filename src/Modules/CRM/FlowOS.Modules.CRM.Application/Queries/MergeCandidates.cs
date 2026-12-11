// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.CRM.Application.Queries;

// #7486 layer 9 — see GetMergeCandidatesQuery.
public sealed record MergeCandidates(IReadOnlyList<MergeCandidate> Similar, IReadOnlyList<MergeCandidate> Others)
{
    public static readonly MergeCandidates None = new([], []);
}
