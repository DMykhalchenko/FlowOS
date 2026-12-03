// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Web.Conversations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X60a (#12102 layer 3) — the founder's welcome queued by a door: nothing without the flag or the founder's account, the founder never welcomes
// himself, and the text is rendered in the language the door names — the request's own, or Ukrainian when the request is not the person's.
public sealed class FounderWelcomeTests
{
    private static readonly Guid FounderId = Guid.NewGuid();
    private static readonly PlatformActorId Person = PlatformActorId.New();

    private readonly RecordingDeferredWork _work = new();
    private readonly IConversationRepository _conversations = Substitute.For<IConversationRepository>();
    private readonly List<Message> _posted = [];
    private readonly List<Conversation> _started = [];

    public FounderWelcomeTests()
    {
        _conversations.AddMessageAsync(Arg.Do<Message>(_posted.Add), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        _conversations.AddAsync(Arg.Do<Conversation>(_started.Add), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
    }

    private FounderWelcome Welcome(IReleaseFlagGate? flags = null, Guid? founder = null) => new(
        flags ?? new OnlyReleaseFlagGate(ReleaseFlags.ConversationsFounderWelcome),
        Options.Create(new FounderWelcomeOptions { AccountId = founder ?? FounderId }),
        _work,
        NullLogger<FounderWelcome>.Instance);

    private async Task RunQueuedAsync()
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddLocalization(o => o.ResourcesPath = "Resources")
            .AddSingleton(_conversations)
            .AddSingleton(TimeProvider.System)
            .AddScoped<PostWelcomeHandler>()
            .BuildServiceProvider();
        foreach (var work in _work.Items)
            await work(services, default);
    }

    private static T InCulture<T>(string culture, Func<T> act)
    {
        var (previous, previousUi) = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            return act();
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (previous, previousUi);
        }
    }

    [Fact]
    public void WithTheFlagOff_NothingIsQueued_WhileWithItOnTheSameCallQueuesOne()
    {
        Welcome(new OffReleaseFlagGate()).QueueStudent(Person, personsOwnRequest: true);
        Assert.Empty(_work.Items);

        Welcome().QueueStudent(Person, personsOwnRequest: true);
        Assert.Single(_work.Items);
    }

    [Fact]
    public void WithoutTheFoundersAccount_NothingIsQueued_AndTheFounderIsNeverWelcomed()
    {
        Welcome(founder: Guid.Empty).QueueStudent(Person, personsOwnRequest: true);
        Welcome().QueueTeaching(PlatformActorId.From(FounderId));

        Assert.Empty(_work.Items);
    }

    [Fact]
    public async Task TheStudentWelcome_IsWrittenByTheFounder_InTheRequestsLanguage()
    {
        InCulture("en", () => { Welcome().QueueStudent(Person, personsOwnRequest: true); return 0; });

        await RunQueuedAsync();

        var message = Assert.Single(_posted);
        var thread = Assert.Single(_started);
        Assert.Equal((MessageKind.WelcomeStudent, PlatformActorId.From(FounderId), ConversationParty.Platform, thread.Id),
            (message.Kind, message.Author, message.OnBehalfOf, message.ConversationId));
        Assert.Contains(ConversationParty.Person(Person), new[] { thread.PartyA, thread.PartyB });
        Assert.StartsWith("Welcome to FlowOS! I'm Danylo, I make FlowOS.\n\nHere", message.Text);
        Assert.EndsWith("I read every message.", message.Text);
    }

    // The request is not the person's (a teacher's device, the Telegram bot): the language is unknown, so Ukrainian even when that request is English.
    [Fact]
    public async Task AWelcomeFromSomeoneElsesRequest_IsUkrainian()
    {
        InCulture("en", () => { Welcome().QueueStudent(Person, personsOwnRequest: false); return 0; });

        await RunQueuedAsync();

        Assert.StartsWith("Вітаємо у FlowOS! Я Данило, я роблю FlowOS.\n\nТут", Assert.Single(_posted).Text);
    }

    [Fact]
    public async Task TheTeachingWelcome_IsTheSecondText_InUkrainianForAUkrainianRequest()
    {
        InCulture("uk", () => { Welcome().QueueTeaching(Person); return 0; });

        await RunQueuedAsync();

        var message = Assert.Single(_posted);
        Assert.Equal(MessageKind.WelcomeTeaching, message.Kind);
        Assert.StartsWith("Тепер у вас тут розклад, запис, оплати й учні.", message.Text);
        Assert.EndsWith("шукаємо перших співавторів.", message.Text);
    }

    // Both texts exist in both catalogues: a key missing from one would render the key itself as the founder's message.
    [Theory]
    [InlineData("uk", FounderWelcome.StudentKey)]
    [InlineData("uk", FounderWelcome.TeachingKey)]
    [InlineData("en", FounderWelcome.StudentKey)]
    [InlineData("en", FounderWelcome.TeachingKey)]
    public void EachTextIsInEachCatalogue(string culture, string key)
    {
        var localizer = new ServiceCollection().AddLogging().AddLocalization(o => o.ResourcesPath = "Resources").BuildServiceProvider()
            .GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.SharedResource>>();

        var found = InCulture(culture, () => localizer[key]);

        Assert.False(found.ResourceNotFound);
        Assert.Contains("FlowOS", found.Value);
    }

    private sealed class RecordingDeferredWork : IDeferredWork
    {
        public List<Func<IServiceProvider, CancellationToken, Task>> Items { get; } = [];

        public void Enqueue(string name, Func<IServiceProvider, CancellationToken, Task> work) => Items.Add(work);
    }
}
