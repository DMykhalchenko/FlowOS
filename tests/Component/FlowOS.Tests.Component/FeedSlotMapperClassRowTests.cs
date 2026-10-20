// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Profile;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #8134 — what the one-line class row reads off a slot reaches the item: its status (cancelled / draft), its format, when it was first announced and when it resumes.
public sealed class FeedSlotMapperClassRowTests
{
    private static FeedSlotDto Slot(string status = "BookingOpen", string format = "InPerson", DateTimeOffset? original = null, DateTimeOffset? resume = null) => new(
        Guid.NewGuid(), "Ранкова Хатха", DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(2), TenantId: null,
        InstructorDisplayName: "Маргарита", CapacityTotal: 10, HallId: null, Format: format, OriginalStart: original, ResumeAtUtc: resume, Status: status);

    private static async Task<IEventFeedItem> MapOneAsync(FeedSlotDto slot)
    {
        var avatars = Substitute.For<IPersonAvatarClient>();
        avatars
            .GetManyAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyDictionary<Guid, string>)new Dictionary<Guid, string>());
        var rows = await FeedSlotMapper.MapAsync([slot], Substitute.For<ITenantRepository>(), Substitute.For<IHallRepository>(), avatars, CancellationToken.None);
        return Assert.Single(rows);
    }

    [Fact]
    public async Task ACancelledSlot_IsACancelledItem_AndADraftIsADraft_AndAnOpenOneIsNeither()
    {
        var cancelled = await MapOneAsync(Slot("Cancelled"));
        var draft = await MapOneAsync(Slot("Draft"));
        var open = await MapOneAsync(Slot());

        Assert.True(cancelled.IsCancelled);
        Assert.False(cancelled.IsDraft);
        Assert.True(draft.IsDraft);
        Assert.False(draft.IsCancelled);
        Assert.False(open.IsCancelled);
        Assert.False(open.IsDraft);
    }

    [Fact]
    public async Task TheFormat_TheFirstAnnouncedStart_AndTheResumeTime_ReachTheItem()
    {
        var original = DateTimeOffset.UtcNow.AddHours(-2);
        var resume = DateTimeOffset.UtcNow.AddMinutes(30);

        var item = await MapOneAsync(Slot(format: "Hybrid", original: original, resume: resume));

        Assert.Equal(ClassFormat.Hybrid, item.ClassFormat);
        Assert.Equal(original, item.OriginalStartUtc);
        Assert.Equal(resume, item.ResumeAtUtc);
    }
}
