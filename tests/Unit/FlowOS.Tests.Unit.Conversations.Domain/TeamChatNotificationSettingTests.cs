// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Conversations.Domain;

// DEC-397 item 6 (board NotifSettingsTeam) — a person's own choice of how the team chats notify them: it belongs to the person, defaults to «лише згадки», and a choice is idempotent.
public sealed class TeamChatNotificationSettingTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TheDefault_IsMentionsOnly() =>
        Assert.Equal(TeamChatNotifyLevel.MentionsOnly, TeamChatNotificationSetting.Default);

    [Fact]
    public void Create_BelongsToThePerson_AndHoldsTheChoice()
    {
        var person = PlatformActorId.New();

        var setting = TeamChatNotificationSetting.Create(person, TeamChatNotifyLevel.All, Now);

        Assert.Equal(person, setting.ActorId);
        Assert.Equal(TeamChatNotifyLevel.All, setting.Level);
        Assert.Equal(Now, setting.UpdatedAt);
    }

    [Fact]
    public void Change_ToAnotherLevel_StoresItAndTheTime()
    {
        var setting = TeamChatNotificationSetting.Create(PlatformActorId.New(), TeamChatNotifyLevel.All, Now);

        setting.Change(TeamChatNotifyLevel.Muted, Now.AddMinutes(5));

        Assert.Equal(TeamChatNotifyLevel.Muted, setting.Level);
        Assert.Equal(Now.AddMinutes(5), setting.UpdatedAt);
    }

    [Fact]
    public void Change_ToTheSameLevel_ChangesNothing_NotEvenTheTime()
    {
        var setting = TeamChatNotificationSetting.Create(PlatformActorId.New(), TeamChatNotifyLevel.All, Now);

        setting.Change(TeamChatNotifyLevel.All, Now.AddHours(1));

        Assert.Equal(Now, setting.UpdatedAt);
    }

    [Fact]
    public void AnUnknownLevel_IsRefused_OnCreateAndOnChange()
    {
        var unknown = (TeamChatNotifyLevel)99;
        var setting = TeamChatNotificationSetting.Create(PlatformActorId.New(), TeamChatNotifyLevel.All, Now);

        Assert.Equal("conversations.team_notify_level_unknown", Assert.Throws<InvalidOperationException>(() => TeamChatNotificationSetting.Create(PlatformActorId.New(), unknown, Now)).Message);
        Assert.Equal("conversations.team_notify_level_unknown", Assert.Throws<InvalidOperationException>(() => setting.Change(unknown, Now)).Message);
        Assert.Equal(TeamChatNotifyLevel.All, setting.Level);
    }
}
