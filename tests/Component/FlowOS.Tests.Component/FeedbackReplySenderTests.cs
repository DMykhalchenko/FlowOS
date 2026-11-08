using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Platform.Application.Feedback;
using FlowOS.Modules.Platform.Domain.Feedback;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Web.Localization;
using FlowOS.Web.Platform;
using FlowOS.Web.Telegram;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #7586 layer 3 — the reply goes to the channel the message names and only there; a missing channel and a failed send are different answers.
public sealed class FeedbackReplySenderTests
{
    private readonly IEmailSender _email = Substitute.For<IEmailSender>();
    private readonly IPlatformTelegramBindingRepository _bindings = Substitute.For<IPlatformTelegramBindingRepository>();
    private readonly IPlatformTelegramBotSender _telegram = Substitute.For<IPlatformTelegramBotSender>();

    private FeedbackReplySender Sender()
    {
        var factory = new ResourceManagerStringLocalizerFactory(
            Microsoft.Extensions.Options.Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
            NullLoggerFactory.Instance);
        return new FeedbackReplySender(_email, _bindings, _telegram, new StringLocalizer<PublicResource>(factory), NullLogger<FeedbackReplySender>.Instance);
    }

    private static FeedbackReplyDelivery ByEmail(string? address = "you@example.com") =>
        new(FeedbackReplyChannel.Email, address, null, 17, "Fixed in the next release");

    [Fact]
    public async Task Email_GoesToTheAddressOfTheMessage_WithTheNumberInTheSubject_AndTheTextInTheBody()
    {
        var captured = new List<EmailMessage>();
        _email.IsConfigured.Returns(true);
        _email.SendAsync(Arg.Do<EmailMessage>(captured.Add), Arg.Any<CancellationToken>()).Returns(true);

        var outcome = await Sender().DeliverAsync(ByEmail(), CancellationToken.None);

        Assert.Equal(FeedbackReplyOutcome.Sent, outcome);
        var sent = Assert.Single(captured);
        Assert.Equal("you@example.com", sent.To);
        Assert.Contains("17", sent.Subject);
        Assert.Contains("Fixed in the next release", sent.Body);
        await _telegram.DidNotReceive().SendAsync(Arg.Any<long>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Email_WithNoAddress_IsNoChannel_AndSendsNothing()
    {
        var outcome = await Sender().DeliverAsync(ByEmail(address: null), CancellationToken.None);

        Assert.Equal(FeedbackReplyOutcome.NoChannel, outcome);
        await _email.DidNotReceive().SendAsync(Arg.Any<EmailMessage>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Email_ThatCannotBeSent_IsFailed(bool configured, bool sends)
    {
        _email.IsConfigured.Returns(configured);
        _email.SendAsync(Arg.Any<EmailMessage>(), Arg.Any<CancellationToken>()).Returns(sends);

        Assert.Equal(FeedbackReplyOutcome.Failed, await Sender().DeliverAsync(ByEmail(), CancellationToken.None));
    }

    [Fact]
    public async Task Telegram_GoesToTheActiveChatOfTheActorTheMessageHolds()
    {
        var actor = PlatformActorId.New();
        var binding = PlatformTelegramBinding.IssueActiveForMerge(actor, 111, 222, new DateTimeOffset(2026, 11, 8, 10, 0, 0, TimeSpan.Zero));
        _bindings.ListActiveByActorAsync(actor, Arg.Any<CancellationToken>()).Returns([binding]);
        _telegram.IsConfigured.Returns(true);
        _telegram.SendAsync(222, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);

        var outcome = await Sender().DeliverAsync(
            new FeedbackReplyDelivery(FeedbackReplyChannel.Telegram, null, actor, 17, "Fixed"), CancellationToken.None);

        Assert.Equal(FeedbackReplyOutcome.Sent, outcome);
        await _email.DidNotReceive().SendAsync(Arg.Any<EmailMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Telegram_WithoutAnActorOrABinding_IsNoChannel()
    {
        var actor = PlatformActorId.New();
        _bindings.ListActiveByActorAsync(actor, Arg.Any<CancellationToken>()).Returns([]);

        var withoutActor = await Sender().DeliverAsync(
            new FeedbackReplyDelivery(FeedbackReplyChannel.Telegram, null, null, 17, "Fixed"), CancellationToken.None);
        var withoutBinding = await Sender().DeliverAsync(
            new FeedbackReplyDelivery(FeedbackReplyChannel.Telegram, null, actor, 17, "Fixed"), CancellationToken.None);

        Assert.Equal(FeedbackReplyOutcome.NoChannel, withoutActor);
        Assert.Equal(FeedbackReplyOutcome.NoChannel, withoutBinding);
        await _telegram.DidNotReceive().SendAsync(Arg.Any<long>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ASenderThatThrows_IsAFailedOutcome_NotAnException()
    {
        _email.IsConfigured.Returns(true);
        _email.SendAsync(Arg.Any<EmailMessage>(), Arg.Any<CancellationToken>()).Returns<bool>(_ => throw new InvalidOperationException("smtp"));

        Assert.Equal(FeedbackReplyOutcome.Failed, await Sender().DeliverAsync(ByEmail(), CancellationToken.None));
    }
}
