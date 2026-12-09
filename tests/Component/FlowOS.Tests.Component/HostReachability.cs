using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Web.Notifications;
using FlowOS.Web.Telegram;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #3893 — builds a real HostChannelReachability over substituted repositories, shared by the three
// host-handler suites so they all express "is this channel connected" the same way.
//
// The default is DELIBERATELY telegramBound: true. Every one of those suites was written before this
// gate existed and asserts that both channels are requested; leaving the default at "not bound" would
// have quietly turned each of them into a test of the unbound path while still passing its old name.
internal static class HostReachability
{
    public static HostChannelReachability For(
        PlatformActorId? actorId, bool telegramBound, bool messengerBound = false, PlatformActorId? platformTelegramActor = null, bool messengerInsideWindow = true)
    {
        var telegram = Substitute.For<ITelegramIdentityBindingRepository>();
        telegram
            .FindActiveByActorIdAsync(Arg.Any<TenantId>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(telegramBound && actorId is { } id ? ABoundBinding(id) : null));

        // Messenger defaults to UNREACHABLE — the common case, and the one the product is in today: the
        // channel got its first requester in #3680 and almost nobody has a page-scoped binding. An empty
        // list rather than a null one, because a null would NullReference inside the filter instead of
        // reporting "not reachable", which is a green for the wrong reason.
        var pageId = new MetaPageId("page-1");
        var messengerBindings = Substitute.For<IMessengerIdentityBindingRepository>();
        messengerBindings
            .FindAllForActorAsync(Arg.Any<TenantId>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<MessengerIdentityBinding>>(
                messengerBound && actorId is { } messengerActor
                    ? [ABoundMessengerBinding(pageId, messengerActor, messengerInsideWindow)]
                    : []));

        // Reachability needs BOTH halves: an Active binding AND a page that is still connected. A test that
        // stubbed only the binding would pass the filter for a page nobody can post to.
        var pages = Substitute.For<IMessengerPageConnectionRepository>();
        pages
            .FindAsync(Arg.Any<TenantId>(), Arg.Any<MetaPageId>(), Arg.Any<MessengerSurface>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<MessengerPageConnection?>(
                messengerBound
                    ? MessengerPageConnection.Connect(
                        TenantId.New(), pageId, MessengerSurface.Facebook, "token", DateTimeOffset.UtcNow)
                    : null));

        // #12203 — the person's own platform-bot binding, the Telegram they signed in with.
        var platformTelegram = Substitute.For<IPlatformTelegramBindingRepository>();
        platformTelegram
            .ListActiveByActorAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<PlatformTelegramBinding>>(
                platformTelegramActor is { } bound && call.ArgAt<PlatformActorId>(0) == bound
                    ? [PlatformTelegramBinding.IssueActiveForMerge(bound, telegramUserId: 555, telegramChatId: 777, new DateTimeOffset(2026, 12, 5, 9, 0, 0, TimeSpan.Zero))]
                    : []));
        var bot = Substitute.For<IPlatformTelegramBotSender>();
        bot.IsConfigured.Returns(true);

        return new HostChannelReachability(
            telegram, messengerBindings, pages, platformTelegramBindings: platformTelegram, platformTelegramBot: bot);
    }

    // The person wrote to the Page just now, so the binding is inside Meta's 24 h window (#12495): outside it the channel is not requested.
    private static MessengerIdentityBinding ABoundMessengerBinding(MetaPageId pageId, PlatformActorId actorId, bool insideWindow)
    {
        var binding = MessengerIdentityBinding.CreateActive(
            TenantId.New(), pageId, pageScopedUserId: "psid-1", MessengerSurface.Facebook,
            actorId, displayName: "Host", localeCode: "uk");
        if (insideWindow)
            binding.UpdateLastMessageSeen();
        return binding;
    }

    private static TelegramIdentityBinding ABoundBinding(PlatformActorId actorId)
    {
        var binding = TelegramIdentityBinding.CreatePending(
            TenantId.New(), telegramUserId: 4242, telegramChatId: 4242, displayName: "Host", languageCode: "uk");
        binding.Activate(actorId);
        return binding;
    }
}
