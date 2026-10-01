// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Relationships;
using Xunit;

namespace FlowOS.Tests.Component;

// #6779 — "the recommender is never told «dismissed»". A Dismissed row never leaves that state, so its lapse is
// derived from age; if Open and Dismissed ever read differently, the permanent block stops being invisible.
public sealed class OwnRecommendationStatusMapperTests
{
    private static readonly DateTimeOffset Sent = new(2026, 10, 1, 10, 0, 0, TimeSpan.Zero);

    private static CollaborationRecommendationDto Dto(RecommendationStatus status) => new(
        CollaborationRecommendationId.New(), RecommendationDirection.StudioToPractitioner, PlatformActorId.New(),
        Guid.NewGuid(), null, status, Sent, null);

    [Theory]
    [InlineData(RecommendationStatus.Open)]
    [InlineData(RecommendationStatus.Dismissed)]
    public void OpenAndDismissed_ReadIdentically_BeforeTheWeekIsUp(RecommendationStatus status) =>
        Assert.Equal(OwnRecommendationStatus.Sent,
            OwnRecommendationStatusMapper.Map(Dto(status), Sent + CollaborationRecommendation.OpenLifetime - TimeSpan.FromMinutes(1)));

    [Theory]
    [InlineData(RecommendationStatus.Open)]
    [InlineData(RecommendationStatus.Dismissed)]
    [InlineData(RecommendationStatus.Expired)]
    public void OpenDismissedAndExpired_ReadIdentically_OnceTheWeekIsUp(RecommendationStatus status) =>
        Assert.Equal(OwnRecommendationStatus.Lapsed,
            OwnRecommendationStatusMapper.Map(Dto(status), Sent + CollaborationRecommendation.OpenLifetime));

    [Fact]
    public void Superseded_IsCollaborating_WhateverTheAge() =>
        Assert.Equal(OwnRecommendationStatus.Collaborating,
            OwnRecommendationStatusMapper.Map(Dto(RecommendationStatus.Superseded), Sent.AddDays(60)));

    [Fact]
    public void TheMapperHasNoValueForDismissed() =>
        Assert.DoesNotContain("Dismiss", string.Join(',', Enum.GetNames<OwnRecommendationStatus>()));
}
