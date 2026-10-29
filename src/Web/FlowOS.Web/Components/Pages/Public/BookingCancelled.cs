// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Components.Pages.Public;

// #9046 — what the confirmation's cancel line tells the page once the booking is cancelled: the outcome, and the amount
// that was paid for the seat when the cancel came inside the free window (null when nothing was paid or nothing comes back).
public sealed record BookingCancelled(CancelOutcome Outcome, long? RefundKopecks);
