// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Scheduling;

// The facts about the CLASS (not the person) that change what a relation may see.
//   Confidential      — D49-D12: names only to the leader; the space and the hall owner see a count; the public sees no counter.
//   RentedOutToOther  — the class is the renter's (hoteling): whoever owns only the space sees a count, not the students.
//   NotForFollowers   — a closed or private class is not shown to a follower at all.
//   FollowerBlocked   — the teacher or the space blocked this follower: they see nothing.
public sealed record EventFacts(bool Confidential = false, bool RentedOutToOther = false, bool NotForFollowers = false, bool FollowerBlocked = false);
