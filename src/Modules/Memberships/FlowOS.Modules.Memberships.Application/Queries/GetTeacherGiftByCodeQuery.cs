// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

/// <summary>D52-X88 (#12603) — what `/gift/{Code}` shows for a teacher's gift. <paramref name="Viewer"/> is whoever is signed in, or null.</summary>
public sealed record GetTeacherGiftByCodeQuery(string Code, PlatformActorId? Viewer);

/// <summary>A teacher's gift as the holder of its link reads it: the words on it and the terms that were paid for. No price and no payment.</summary>
/// <param name="State">The effective state: a gift past its date already reads <see cref="GiftState.Expired"/>.</param>
public sealed record TeacherGiftByCodeDto(
    PlatformActorId TeacherId,
    GiftState State,
    string RecipientName,
    string? Wish,
    DateTimeOffset ValidUntil,
    PlatformActorId Buyer,
    bool ActivatedByViewer,
    DateTimeOffset? ActivatedAt,
    string PlanName,
    int VisitCount,
    bool IsUnlimited,
    int ValidityDays,
    PlanScope Scope);

public sealed class GetTeacherGiftByCodeQueryHandler
{
    private readonly ITeacherMembershipRepository _repository;
    private readonly TimeProvider _time;

    public GetTeacherGiftByCodeQueryHandler(ITeacherMembershipRepository repository, TimeProvider time)
    {
        _repository = repository;
        _time = time;
    }

    /// <summary>Null for a text that is not a code and for a code no teacher's gift has.</summary>
    public async Task<TeacherGiftByCodeDto?> HandleAsync(GetTeacherGiftByCodeQuery query, CancellationToken cancellationToken)
    {
        if (!GiftCode.TryParse(query.Code, out var code))
            return null;

        var gift = await _repository.FindGiftByCodeAsync(code, cancellationToken).ConfigureAwait(false);
        if (gift is null)
            return null;

        var order = await _repository.FindGiftOrderAsync(new TeacherGiftOrderId(gift.PurchaseId), gift.Buyer, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("gift.invalid");

        return new TeacherGiftByCodeDto(
            gift.ActorId,
            gift.IsPastDate(_time.GetUtcNow()) ? GiftState.Expired : gift.State,
            gift.RecipientName,
            gift.Wish,
            gift.ValidUntil,
            gift.Buyer,
            gift.State == GiftState.Activated && query.Viewer is { } viewer && gift.ActivatedBy == viewer,
            gift.ActivatedAt,
            order.PlanName,
            order.VisitCount,
            order.IsUnlimited,
            order.ValidityDays,
            order.Scope);
    }
}
