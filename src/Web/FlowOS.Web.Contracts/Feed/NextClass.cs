// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Feed;

/// <summary>
/// The class to offer a person who attended one and has nothing booked (D52-X108). <paramref name="AfterSlotId"/> and
/// <paramref name="AfterEndUtc"/> are the attended class the offer follows: a surface that can be dismissed keys on them.
/// </summary>
public sealed record NextClass(
    Guid SlotId, string Title, DateTimeOffset StartUtc, string? DisciplineKey, string? LeaderName, Guid AfterSlotId, DateTimeOffset AfterEndUtc);
