// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;

namespace FlowOS.Web.FirstParty;

// What GET /api/me/studios/{slug}/classes answers and IPublicScheduleClient.GetPublicCalendarAsync returns, as one record both sides share.
public sealed record FirstPartyCalendar(string? StudioName, IReadOnlyList<PublicClassSlot> Slots, TrialClassPolicyResult Trial);
