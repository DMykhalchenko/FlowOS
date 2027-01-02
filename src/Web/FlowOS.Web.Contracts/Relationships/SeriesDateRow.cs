// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Relationships;

/// <summary>One date of a series somebody can still book; <see cref="FreePlaces"/> is null for a class with no capacity limit.</summary>
public sealed record SeriesDateRow(Guid SlotId, DateTimeOffset StartUtc, DateTimeOffset EndUtc, int? FreePlaces);
