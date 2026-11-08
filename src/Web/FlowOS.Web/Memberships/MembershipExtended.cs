// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Memberships;

// What the extension sheet reports once the new end is saved. AmountUah is set only when the studio chose to take payment for it.
public sealed record MembershipExtended(Guid MembershipId, Guid ClientId, DateOnly NewEnd, decimal? AmountUah);
