// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.FirstParty;

/// <summary>#14033 — the words of a gift, as the first-party API takes them.</summary>
public sealed record PlanGiftRequest(string? RecipientName, string? Wish);
