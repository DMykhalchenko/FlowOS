// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Web.LiveSignals;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X32 — «no sound when the person is already on the screen of that event». Only a route that IS the event's own screen counts.
public sealed class EventSoundRulesTests
{
    private static readonly Guid Chat = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid OtherChat = Guid.Parse("33333333-3333-3333-3333-333333333333");

    [Fact]
    public void AMessage_IsSilent_InTheConversationItBelongsTo() =>
        Assert.True(EventSoundRules.IsOnTheScreenOfTheEvent(EventSound.Message, $"/me/messages/c/{Chat}", "", Chat));

    [Theory]
    [InlineData("/me/messages")]
    [InlineData("/me/feed")]
    [InlineData("/calendar")]
    public void AMessage_Sounds_OnAnyScreenThatIsNotItsConversation(string path) =>
        Assert.False(EventSoundRules.IsOnTheScreenOfTheEvent(EventSound.Message, path, "", Chat));

    [Fact]
    public void AMessage_Sounds_WhenAnotherConversationIsOpen() =>
        Assert.False(EventSoundRules.IsOnTheScreenOfTheEvent(EventSound.Message, $"/me/messages/c/{OtherChat}", "", Chat));

    [Fact]
    public void APayment_IsSilent_OnThePaymentsList_AndSoundsElsewhere()
    {
        Assert.True(EventSoundRules.IsOnTheScreenOfTheEvent(EventSound.Payment, "/me/feed", "?group=payments", null));
        Assert.True(EventSoundRules.IsOnTheScreenOfTheEvent(EventSound.Payment, "/me/feed/", "?x=1&group=payments", null));
        Assert.False(EventSoundRules.IsOnTheScreenOfTheEvent(EventSound.Payment, "/me/feed", "?group=classes", null));
        Assert.False(EventSoundRules.IsOnTheScreenOfTheEvent(EventSound.Payment, "/me/feed", "", null));
    }

    [Theory]
    [InlineData(EventSound.Booking)]
    [InlineData(EventSound.Attention)]
    public void ABookingOrAnAttention_HasNoScreenOfItsOwn_SoItSoundsEverywhere(EventSound sound) =>
        Assert.False(EventSoundRules.IsOnTheScreenOfTheEvent(sound, "/me/feed", "?group=payments", null));

    [Theory]
    [InlineData(EventSound.Payment, "payment")]
    [InlineData(EventSound.Message, "message")]
    [InlineData(EventSound.Booking, "booking")]
    [InlineData(EventSound.Attention, "attention")]
    public void EachSound_HasTheNameSoundsJsPlays(EventSound sound, string name) =>
        Assert.Equal(name, EventSoundRules.ClientName(sound));
}
