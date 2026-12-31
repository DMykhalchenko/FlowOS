// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Security.Claims;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Pages.Notifications;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Conversations;
using FlowOS.Web.Localization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FlowOS.Tests.Component;

// #13895 — a load that failed names what did not load: seven places said «сповіщення» (notifications) about conversations, messages, templates and people.
public sealed class PeopleAndMessagesLoadFailureTests : FlowOSTestContext
{
    private const string Conversations = "We couldn't load your conversations. Try again.";
    private const string Messages = "We couldn't load the messages. Try again.";
    private const string Templates = "We couldn't load the templates. Try again.";
    private const string People = "We couldn't load the list of people. Try again.";

    private readonly IConversationsClient _conversations = Substitute.For<IConversationsClient>();
    private readonly ITeamChatClient _team = Substitute.For<ITeamChatClient>();
    private readonly IUserTemplatesClient _templates = Substitute.For<IUserTemplatesClient>();
    private readonly ILeaderAddClient _leader = Substitute.For<ILeaderAddClient>();
    private readonly ISendToBookedClient _booked = Substitute.For<ISendToBookedClient>();
    private readonly IOwnClassBroadcastClient _own = Substitute.For<IOwnClassBroadcastClient>();

    public PeopleAndMessagesLoadFailureTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton(_conversations);
        Services.AddSingleton(_team);
        Services.AddSingleton(_templates);
        Services.AddSingleton(_leader);
        Services.AddSingleton(_booked);
        Services.AddSingleton(_own);
    }

    private static InvalidOperationException Boom => new("boom");

    private void AssertSays<TComponent>(string words, Action<ComponentParameterCollectionBuilder<TComponent>>? parameters = null) where TComponent : IComponent
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("platform_actor_id", Guid.NewGuid().ToString())], "test"));
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(x => x.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<TComponent>(b => parameters?.Invoke(b)));

        cut.WaitForAssertion(() =>
        {
            Assert.Contains(words, cut.Find("[role=alert]").TextContent, StringComparison.Ordinal);
            Assert.DoesNotContain("notifications", cut.Find("[role=alert]").TextContent, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void TheListOfConversations_SaysConversations()
    {
        _conversations.ListAsync(default, default!, default).ThrowsAsyncForAnyArgs(Boom);
        AssertSays<InboxMessagesTab>(Conversations);
    }

    [Fact]
    public void AConversation_SaysMessages()
    {
        _conversations.OpenAsync(default, default!, default, default, default).ThrowsAsyncForAnyArgs(Boom);
        AssertSays<InboxConversation>(Messages, b => b.Add(x => x.ConversationId, Guid.NewGuid()));
    }

    [Fact]
    public void TheTeamChat_SaysMessages()
    {
        _team.OpenAsync(default, default, default, default).ThrowsAsyncForAnyArgs(Boom);
        AssertSays<TeamChatPane>(Messages, b => b.Add(x => x.ChatId, Guid.NewGuid()));
    }

    [Fact]
    public void TheNewChatPicker_SaysPeople()
    {
        _conversations.ListNewChatCandidatesAsync(default, default!, default).ThrowsAsyncForAnyArgs(Boom);
        AssertSays<NewChatPicker>(People);
    }

    [Fact]
    public void TheTemplates_SayTemplates()
    {
        _templates.ListAsync(default, default, default).ThrowsAsyncForAnyArgs(Boom);
        AssertSays<TemplatesPanel>(Templates);
    }

    [Fact]
    public void AddingToALedClass_SaysPeople()
    {
        _leader.GetOptionsAsync(default, default, default, default).ThrowsAsyncForAnyArgs(Boom);
        AssertSays<LeaderAddStep>(People, b => b.Add(x => x.SlotId, Guid.NewGuid()).Add(x => x.ActorId, Guid.NewGuid()));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WritingToTheBooked_SaysPeople(bool ofASpace)
    {
        _booked.PreviewAsync(default, default, default, default).ThrowsAsyncForAnyArgs(Boom);
        _own.PreviewAsync(default, default, default).ThrowsAsyncForAnyArgs(Boom);
        AssertSays<WriteToBookedStep>(People, b => b.Add(x => x.SlotId, Guid.NewGuid()).Add(x => x.TenantId, ofASpace ? Guid.NewGuid() : null));
    }

    [Theory]
    [InlineData("Messages.LoadFailed", "розмови")]
    [InlineData("Inbox.Convo.LoadFailed", "повідомлення")]
    [InlineData("Templates.LoadFailed", "шаблони")]
    [InlineData("People.LoadFailed", "список людей")]
    [InlineData("MyNotifications.ErrorBody", "сповіщення")]
    public void InUkrainian_EachNamesItsOwnThing(string key, string thing)
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("uk");
            var text = Services.GetRequiredService<IStringLocalizer<SharedResource>>()[key];

            Assert.False(text.ResourceNotFound);
            Assert.StartsWith($"Не вдалося завантажити {thing}. Спробуйте ще раз", text.Value, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }
}
