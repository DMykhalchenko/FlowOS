// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.Events;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Conversations.Domain;

// DEC-397 — the team chat of a space: one chat, many parties, owned by the space.
public sealed class TeamConversationTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Open_BelongsToTheSpace_AndSaysSo()
    {
        var space = TenantId.New();

        var chat = TeamConversation.Open(space, Now);

        Assert.Equal(space, chat.TenantId);
        Assert.Equal(Now, chat.StartedAt);
        Assert.Null(chat.LastMessageAt);
        var opened = Assert.IsType<TeamConversationOpened>(Assert.Single(chat.DomainEvents));
        Assert.Equal(chat.Id, opened.ConversationId);
    }

    [Fact]
    public void Post_StoresTheAuthor_TheSpaceItBelongsTo_AndRaisesTheEvent()
    {
        var chat = TeamConversation.Open(TenantId.New(), Now);
        chat.ClearDomainEvents();
        var teacher = PlatformActorId.New();

        var message = chat.Post(teacher, onBehalfOfSpace: false, "Добрий вечір", Now.AddMinutes(5));

        Assert.Equal(teacher, message.Author);
        Assert.Equal(chat.TenantId, message.TenantId);
        Assert.Equal(chat.Id, message.ConversationId);
        Assert.False(message.OnBehalfOfSpace);
        Assert.Equal("Добрий вечір", message.Text);
        Assert.Equal(Now.AddMinutes(5), chat.LastMessageAt);
        var posted = Assert.IsType<TeamMessagePosted>(Assert.Single(chat.DomainEvents));
        Assert.Equal(teacher, posted.Author);
        Assert.False(posted.OnBehalfOfSpace);
    }

    [Fact]
    public void AnOwnerWritingForTheSpace_IsMarked_ButTheirNameIsStillStored()
    {
        var chat = TeamConversation.Open(TenantId.New(), Now);
        var owner = PlatformActorId.New();

        var message = chat.Post(owner, onBehalfOfSpace: true, "Зал зайнятий", Now);

        Assert.True(message.OnBehalfOfSpace);
        Assert.Equal(owner, message.Author);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AnEmptyMessage_IsRefused_AndLeavesTheChatUntouched(string? text)
    {
        var chat = TeamConversation.Open(TenantId.New(), Now);
        chat.ClearDomainEvents();

        var ex = Assert.Throws<InvalidOperationException>(() => chat.Post(PlatformActorId.New(), false, text, Now));

        Assert.Equal("conversations.message_empty", ex.Message);
        Assert.Null(chat.LastMessageAt);
        Assert.Empty(chat.DomainEvents);
    }

    [Fact]
    public void Redact_RemovesTheText_ButKeepsWhoWroteAndWhen()
    {
        var chat = TeamConversation.Open(TenantId.New(), Now);
        var author = PlatformActorId.New();
        var message = chat.Post(author, false, "секрет", Now);

        message.Redact();
        message.Redact();   // an erasure is delivered at least once

        Assert.True(message.IsRedacted);
        Assert.Equal(string.Empty, message.Text);
        Assert.Equal(author, message.Author);
        Assert.Equal(Now, message.SentAt);
    }

    [Fact]
    public void TheReadMark_OnlyMovesForward()
    {
        var chat = TeamConversation.Open(TenantId.New(), Now);
        var mark = TeamReadMark.Start(chat.Id, chat.TenantId, PlatformActorId.New(), Now);

        Assert.True(mark.Advance(Now.AddMinutes(3)));
        Assert.False(mark.Advance(Now.AddMinutes(1)));
        Assert.False(mark.Advance(Now.AddMinutes(3)));
        Assert.Equal(Now.AddMinutes(3), mark.ReadUpTo);
        Assert.Equal(chat.TenantId, mark.TenantId);
    }
    // DEC-397 item 6 — a mention is the id of a person the author chose, stored with the message: made canonical here (each once, never the author) and carried on the event, the only thing the push reads.
    [Fact]
    public void Post_StoresTheMentionsOnce_NeverTheAuthor_AndCarriesThemOnTheEvent()
    {
        var chat = TeamConversation.Open(TenantId.New(), Now);
        chat.ClearDomainEvents();
        var author = PlatformActorId.New();
        var maria = PlatformActorId.New();
        var olena = PlatformActorId.New();

        var message = chat.Post(author, onBehalfOfSpace: false, "@Марія, @Олена", Now, mentions: [maria, author, olena, maria]);

        Assert.Equal([maria.Value, olena.Value], message.MentionedActorIds);
        var posted = Assert.IsType<TeamMessagePosted>(Assert.Single(chat.DomainEvents));
        Assert.Equal([maria, olena], posted.Mentions);
    }

    [Fact]
    public void Post_WithNoMentions_StoresNone_NotNull()
    {
        var chat = TeamConversation.Open(TenantId.New(), Now);

        var message = chat.Post(PlatformActorId.New(), onBehalfOfSpace: false, "Добрий вечір", Now);

        Assert.Empty(message.MentionedActorIds);
    }

    [Fact]
    public void Post_RefusesMoreMentionsThanTheCap_AndStoresNothing()
    {
        var chat = TeamConversation.Open(TenantId.New(), Now);
        chat.ClearDomainEvents();
        var tooMany = Enumerable.Range(0, TeamMessage.MaxMentions + 1).Select(_ => PlatformActorId.New()).ToList();

        var refusal = Assert.Throws<InvalidOperationException>(() => chat.Post(PlatformActorId.New(), onBehalfOfSpace: false, "всім", Now, mentions: tooMany));

        Assert.Equal("conversations.team_too_many_mentions", refusal.Message);
        Assert.Empty(chat.DomainEvents);
        Assert.Null(chat.LastMessageAt);
    }

    [Fact]
    public void Post_AtTheCap_IsAccepted()
    {
        var chat = TeamConversation.Open(TenantId.New(), Now);
        var atCap = Enumerable.Range(0, TeamMessage.MaxMentions).Select(_ => PlatformActorId.New()).ToList();

        Assert.Equal(TeamMessage.MaxMentions, chat.Post(PlatformActorId.New(), onBehalfOfSpace: false, "всім", Now, mentions: atCap).MentionedActorIds.Length);
    }

    [Fact]
    public void Redact_ClearsTheMentionsWithTheText()
    {
        var chat = TeamConversation.Open(TenantId.New(), Now);
        var message = chat.Post(PlatformActorId.New(), onBehalfOfSpace: false, "@Марія", Now, mentions: [PlatformActorId.New()]);

        message.Redact();

        Assert.Empty(message.MentionedActorIds);
        Assert.True(message.IsRedacted);
    }
}
