// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;

namespace FlowOS.Web.Scheduling;

// One row of board MyRequestsCalendar. StartUtc is null for a draft saved before it was given a time — that row sits in «Без дати», dated by UpdatedAt («збережено <date>»).
// A PENDING row also carries what the author's own sheet draws (board HostingRequestAuthor, #8518): the studio it was sent to, the end of the class, its seats, price and format.
public sealed record MyRequestRow(
    Guid Id, MyRequestKind Kind, string Title, string StudioName, DateTimeOffset? StartUtc, DateTimeOffset UpdatedAt,
    Guid StudioTenantId = default, DateTimeOffset? EndUtc = null, int? Seats = null, long? PriceKopecks = null, ClassFormat? Format = null);
