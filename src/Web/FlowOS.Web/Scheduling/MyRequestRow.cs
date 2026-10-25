// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Scheduling;

// One row of board MyRequestsCalendar. StartUtc is null for a draft saved before it was given a time — that row sits in «Без дати», dated by UpdatedAt («збережено <date>»).
public sealed record MyRequestRow(Guid Id, MyRequestKind Kind, string Title, string StudioName, DateTimeOffset? StartUtc, DateTimeOffset UpdatedAt);
