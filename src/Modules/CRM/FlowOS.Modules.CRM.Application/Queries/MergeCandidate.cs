// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.CRM.Application.Queries;

// #7486 layer 9 — see GetMergeCandidatesQuery.
/// <param name="CandidateSurvives">True when the candidate is the card that stays (it has the account, the started one has not).</param>
public sealed record MergeCandidate(ClientDto Client, MergeSimilarity? Similarity, bool CandidateSurvives);
