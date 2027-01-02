// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Web.CRM;
using FlowOS.Web.Localization;
using FlowOS.Web.Messenger;
using FlowOS.Web.Notifications;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Settings;
using FlowOS.Web.Shell;
using FlowOS.Web.Student;
using FlowOS.Web.Telegram;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #13890 — which channels the app is told of, and that a link is made only when it is asked for and only for a space of the person's own.
public sealed class MySettingsClientTests
{
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());
    private static readonly TenantId WithBot = new(Guid.NewGuid());
    private static readonly TenantId WithoutBot = new(Guid.NewGuid());

    private readonly ITelegramConnectClient _telegram = Substitute.For<ITelegramConnectClient>();
    private readonly ICrmAdminClient _crm = Substitute.For<ICrmAdminClient>();
    private readonly IPersonFactsReader _people = Substitute.For<IPersonFactsReader>();
    private readonly FakePersonAvatarClient _photos = new();
    private readonly MySettingsClient _client;

    public MySettingsClientTests()
    {
        var bots = Substitute.For<ITelegramBotIdentityProvider>();
        bots.GetBotUsernameAsync(WithBot, Arg.Any<CancellationToken>()).Returns("lotus_bot");
        bots.GetBotUsernameAsync(WithoutBot, Arg.Any<CancellationToken>()).Returns((string?)null);
        _crm.GetStudiosWhereActorIsClientAsync(Actor.Value, Arg.Any<CancellationToken>()).Returns([(WithBot, Guid.NewGuid(), "Лотос"), (WithoutBot, Guid.NewGuid(), "Верба")]);

        var messenger = Substitute.For<IPlatformMessengerConnectClient>();
        messenger.GetAsync(Actor.Value, Arg.Any<CancellationToken>()).Returns([]);
        var notifications = Substitute.For<INotificationsAdminClient>();
        notifications.GetQuietHoursAsync(Actor.Value, "Europe/Kyiv", Arg.Any<CancellationToken>()).Returns(NotificationsAdminResult<QuietHoursDto>.Success(QuietHoursDto.Disabled("Europe/Kyiv")));
        var text = Substitute.For<IStringLocalizer<PublicResource>>();
        var shared = Substitute.For<IStringLocalizer<SharedResource>>();
        shared[Arg.Any<string>()].Returns(c => new LocalizedString(c.Arg<string>(), c.Arg<string>()));

        var scopes = new ServiceCollection().AddSingleton(bots).AddSingleton(Substitute.For<ITelegramIdentityBindingRepository>()).BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
        _client = new MySettingsClient(Substitute.For<IPractitionerClient>(), Substitute.For<IStudentClient>(), _people, _photos, Substitute.For<ICityReference>(),
            notifications, _telegram, messenger, _crm, scopes, TimeProvider.System, text, shared);
    }

    // #14123 — the answer is what stands, read back after the change.
    [Fact]
    public async Task APhoto_IsKept_AndRemoved_AndTheAnswerIsWhatStands()
    {
        _people.ReadAsync(Actor, Arg.Any<CancellationToken>()).Returns(new PersonFacts("Олена", "О", "/media/stands"));

        Assert.Equal(new PhotoSaved("/media/stands"), await _client.SavePhotoAsync(Actor, "image/png", [1], CancellationToken.None));
        Assert.Equal("image/png", _photos.LastSetContentType);
        Assert.Equal(new PhotoSaved("/media/stands"), await _client.RemovePhotoAsync(Actor, CancellationToken.None));
        Assert.Equal(1, _photos.ClearCalls);
    }

    [Fact]
    public async Task ASpaceWithABot_IsOffered_AndReadingMakesNoLink()
    {
        var read = await _client.GetNoticesAsync(Actor, "Europe/Kyiv", CancellationToken.None);

        Assert.Equal([new NoticeChannel(NoticeChannelKind.Telegram, WithBot.Value, "Лотос", Connected: false)], read.Channels);
        await _telegram.DidNotReceive().GetAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task WithFlowOSsOwnBot_ThereIsOneRow_AndNothingToConnectBySpace()
    {
        _telegram.HasActivePlatformBindingAsync(Actor.Value, Arg.Any<CancellationToken>()).Returns(true);

        var read = await _client.GetNoticesAsync(Actor, "Europe/Kyiv", CancellationToken.None);

        Assert.Equal([new NoticeChannel(NoticeChannelKind.Telegram, null, null, Connected: true)], read.Channels);
    }

    [Fact]
    public async Task ALink_IsMadeForASpaceOfThePersonsOwn_AndForNoOther()
    {
        var stranger = Guid.NewGuid();
        _telegram.GetAsync(Arg.Any<Guid>(), Actor.Value, Arg.Any<CancellationToken>()).Returns(new TelegramConnectionDto(false, "https://t.me/lotus_bot?start=1"));

        Assert.Equal(new NoticeChannelLink("https://t.me/lotus_bot?start=1"), await _client.ConnectAsync(Actor, NoticeChannelKind.Telegram, WithBot.Value, CancellationToken.None));
        Assert.Equal(new NoticeChannelLink(null, "Notifications.SaveFailed"), await _client.ConnectAsync(Actor, NoticeChannelKind.Telegram, stranger, CancellationToken.None));
        await _telegram.DidNotReceive().GetAsync(stranger, Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }
}
