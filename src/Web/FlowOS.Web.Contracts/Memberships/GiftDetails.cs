// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Web.Memberships;

/// <summary>The words and terms of a gift, with the space they belong to. <see cref="GiverName"/> is null when the buyer has no name fit to show; a <see cref="SpaceSuspended"/> space takes no booking and
/// the page offers no way into it (D52-X39f).</summary>
public sealed record GiftDetails(
    Guid TenantId,
    string StudioName,
    string StudioSlug,
    bool SpaceSuspended,
    string? GiverName,
    string RecipientName,
    string? Wish,
    DateTimeOffset ValidUntil,
    DateTimeOffset? ActivatedAt,
    string PlanName,
    int VisitCount,
    bool IsUnlimited,
    int ValidityDays,
    int? FirstVisitStartWithinDays,
    PlanScope Scope,
    bool FromTeacher = false,
    DateOnly? EndsIfActivatedToday = null);
