// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.CRM;

// What the «Учні» table says about one person's membership (#8286, DEC-277 D27-S7): the one they would draw on today —
// the plan and the studio's day it runs to — and whether that day is near. A person with no usable membership has NO
// summary; the table calls them «Разові» only when the read worked. A visit-counted one carries what is left (#13597); null is unlimited.
public sealed record ClientMembershipSummary(string PlanName, DateOnly ValidUntil, bool EndsSoon, int? RemainingVisits = null);
