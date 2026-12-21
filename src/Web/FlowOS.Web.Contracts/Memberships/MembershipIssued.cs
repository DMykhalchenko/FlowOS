// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Memberships;

// What the issue sheet reports once the membership is saved. AmountUah is set only when the studio chose to take payment for it; PaymentId is the key of that payment (the order of the
// payment carries it), minted with the membership so a repeated start never charges twice.
public sealed record MembershipIssued(
    Guid MembershipId, Guid ClientId, DateOnly ValidUntil, decimal? AmountUah, Guid PaymentId, string ClientName, string PlanName);
