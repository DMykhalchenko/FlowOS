using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Application.Merges;
using FlowOS.Modules.Platform.Domain.Identity;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// DEC-315 item 3 (#7579): exactly one SMS after a merge, to the phone of the surviving account.
public sealed class NotifyMergeSurvivorHandlerTests
{
    private const string Words = "FlowOS: your two accounts were merged.";

    [Fact]
    public async Task Handle_SendsOneMessage_ToTheSurvivorsPhone_WithTheGivenWords()
    {
        var survivor = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380501234567"));
        var store = Substitute.For<IAccountMergeStore>();
        store.FindAsync(survivor.Id, Arg.Any<CancellationToken>()).Returns(survivor);
        var sms = Substitute.For<ISmsSender>();
        sms.SendAsync(Arg.Any<SmsMessage>(), Arg.Any<CancellationToken>()).Returns(true);

        var outcome = await new NotifyMergeSurvivorHandler(store, sms)
            .HandleAsync(new NotifyMergeSurvivorCommand(survivor.Id, Words), CancellationToken.None);

        Assert.Equal(MergeSurvivorNotice.Sent, outcome);
        await sms.Received(1).SendAsync(Arg.Is<SmsMessage>(m => m.To == "+380501234567" && m.Text == Words), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ForASurvivorWithNoPhone_SendsNothing()
    {
        var survivor = FlowOSUser.CreateReviewAccount("only-email@example.test");
        var store = Substitute.For<IAccountMergeStore>();
        store.FindAsync(survivor.Id, Arg.Any<CancellationToken>()).Returns(survivor);
        var sms = Substitute.For<ISmsSender>();

        var outcome = await new NotifyMergeSurvivorHandler(store, sms)
            .HandleAsync(new NotifyMergeSurvivorCommand(survivor.Id, Words), CancellationToken.None);

        Assert.Equal(MergeSurvivorNotice.NoPhone, outcome);
        await sms.DidNotReceive().SendAsync(Arg.Any<SmsMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_WhenTheProviderCannotSendNow_Throws_SoTheOutboxRetriesAndNothingWasSent()
    {
        var survivor = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380501234567"));
        var store = Substitute.For<IAccountMergeStore>();
        store.FindAsync(survivor.Id, Arg.Any<CancellationToken>()).Returns(survivor);
        var sms = Substitute.For<ISmsSender>();
        sms.SendAsync(Arg.Any<SmsMessage>(), Arg.Any<CancellationToken>()).Returns(false);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new NotifyMergeSurvivorHandler(store, sms)
            .HandleAsync(new NotifyMergeSurvivorCommand(survivor.Id, Words), CancellationToken.None));

        Assert.Equal("identity_repair.merge_sms_not_sent", ex.Message);
    }
}
