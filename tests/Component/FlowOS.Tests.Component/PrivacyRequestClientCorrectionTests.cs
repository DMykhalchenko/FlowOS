using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Web.Conversations;
using FlowOS.Web.Localization;
using FlowOS.Web.Privacy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #10541, D52-X84: a correction is the person's text written into «Підтримка FlowOS» under a mark, and then the request in the operator queue — in that order, and a
// refused request leaves no message behind.
public sealed class PrivacyRequestClientCorrectionTests
{
    private static readonly Guid Actor = Guid.Parse("a0a0a0a0-0000-4000-8000-000000000001");
    private static readonly Guid Thread = Guid.Parse("c0c0c0c0-0000-4000-8000-000000000002");

    [Fact]
    public async Task Sending_WritesTheMarkedTextToSupport_ThenFilesTheRequest_AndNamesTheConversation()
    {
        var (client, conversations, repository) = Build(open: false);

        var result = await client.RequestDataCorrectionAsync(Actor, "  Marked absent on 3 December  ", CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal(Thread, result.ConversationId);
        await conversations.Received(1).SendToSupportAsync(Actor, null, "Data correction request · Marked absent on 3 December", Arg.Any<CancellationToken>());
        await repository.Received(1).AddAsync(Arg.Is<PrivacyRequest>(r => r.RequestType == PrivacyRequestType.DataCorrection), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnOpenCorrection_IsRefusedBeforeAnythingIsWritten()
    {
        var (client, conversations, repository) = Build(open: true);

        var result = await client.RequestDataCorrectionAsync(Actor, "Marked absent on 3 December", CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("privacy.request_already_pending", result.ErrorCode);
        await conversations.DidNotReceiveWithAnyArgs().SendToSupportAsync(default, default, default, default);
        await repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task NoText_IsRefused_NothingSent(string text)
    {
        var (client, conversations, _) = Build(open: false);

        var result = await client.RequestDataCorrectionAsync(Actor, text, CancellationToken.None);

        Assert.False(result.Success);
        await conversations.DidNotReceiveWithAnyArgs().SendToSupportAsync(default, default, default, default);
    }

    [Fact]
    public async Task TextOverTheLimit_IsRefused()
    {
        var (client, conversations, _) = Build(open: false);

        var result = await client.RequestDataCorrectionAsync(Actor, new string('x', PrivacyRequestClient.MaxCorrectionLength + 1), CancellationToken.None);

        Assert.False(result.Success);
        await conversations.DidNotReceiveWithAnyArgs().SendToSupportAsync(default, default, default, default);
    }

    [Fact]
    public async Task AMessageSupportRefuses_FilesNoRequest()
    {
        var (client, conversations, repository) = Build(open: false);
        conversations.SendToSupportAsync(default, default, default, default).ReturnsForAnyArgs(ConversationsResult<Guid>.Refused("conversations.not_allowed"));

        var result = await client.RequestDataCorrectionAsync(Actor, "Marked absent on 3 December", CancellationToken.None);

        Assert.False(result.Success);
        await repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    private static (PrivacyRequestClient Client, IConversationsClient Conversations, IPrivacyRequestRepository Repository) Build(bool open)
    {
        var repository = Substitute.For<IPrivacyRequestRepository>();
        IReadOnlyList<PrivacyRequest> mine = open
            ? [PrivacyRequest.Request(new PlatformActorId(Actor), PrivacyRequestType.DataCorrection, new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero))]
            : [];
        repository.GetAllByActorAsync(default, default).ReturnsForAnyArgs(mine);
        repository.FindOpenRequestAsync(default, default, default).ReturnsForAnyArgs(open ? mine[0] : null);

        var conversations = Substitute.For<IConversationsClient>();
        conversations.SendToSupportAsync(default, default, default, default).ReturnsForAnyArgs(ConversationsResult<Guid>.Success(Thread));

        var services = new ServiceCollection();
        services.AddSingleton(repository);
        services.AddSingleton(conversations);
        services.AddSingleton<IStringLocalizer<SharedResource>>(new MarkLocalizer());
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<GetMyPrivacyRequestsQueryHandler>();
        services.AddScoped<RequestDataCorrectionHandler>();
        var provider = services.BuildServiceProvider();
        return (new PrivacyRequestClient(provider.GetRequiredService<IServiceScopeFactory>()), conversations, repository);
    }

    private sealed class MarkLocalizer : IStringLocalizer<SharedResource>
    {
        public LocalizedString this[string name] => new(name, name == "PrivacySettings.CorrectionThreadMark" ? "Data correction request" : name);

        public LocalizedString this[string name, params object[] arguments] => this[name];

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
