// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Web.Privacy;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #13964 — the requests of the person, as the app's «Приватність» reads them.
public sealed class MyPrivacyClientTests
{
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());
    private static readonly DateTimeOffset Day = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

    private readonly IPrivacyRequestClient _privacy = Substitute.For<IPrivacyRequestClient>();

    private Task<MyPrivacy> ReadAsync(params PrivacyRequestDto[] requests)
    {
        _privacy.GetMyRequestsAsync(Actor.Value, Arg.Any<CancellationToken>()).Returns(requests);
        return new MyPrivacyClient(_privacy).GetAsync(Actor, CancellationToken.None);
    }

    private static PrivacyRequestDto Request(string kind, string status, int day, int? answered = null) =>
        new(Guid.NewGuid(), kind, status, Day.AddDays(day), answered is { } a ? Day.AddDays(a) : null);

    [Fact]
    public async Task NoRequests_IsAnEmptySection() => Assert.Equal(new MyPrivacy(null, null, false, null), await ReadAsync());

    [Fact]
    public async Task AnOpenRequest_OutranksTheAnsweredOnes_AndOfThoseTheLastOneStands()
    {
        var section = await ReadAsync(
            Request("DataExport", "Completed", 0, 9), Request("DataExport", "Requested", 1),
            Request("AccountDeletion", "Completed", 0, 1), Request("AccountDeletion", "Rejected", 2, 3));

        Assert.Equal(new MyPrivacyRequest(MyPrivacyRequestState.Open, Day.AddDays(1)), section.Copy);
        Assert.Equal(new MyPrivacyRequest(MyPrivacyRequestState.Rejected, Day.AddDays(3)), section.Deletion);
        Assert.False(section.CorrectionOpen);
    }

    // The status page of a deletion lets the person withdraw it; nobody refused them.
    [Fact]
    public async Task AWithdrawnRequest_IsAsIfItHadNotBeenMade() => Assert.Null((await ReadAsync(Request("AccountDeletion", "Cancelled", 0, 1))).Deletion);

    [Fact]
    public async Task AnAnsweredCorrection_CanBeAskedForAgain()
    {
        Assert.False((await ReadAsync(Request("DataCorrection", "Completed", 0, 1))).CorrectionOpen);
        Assert.True((await ReadAsync(Request("DataCorrection", "Requested", 0))).CorrectionOpen);
    }

    [Fact]
    public async Task ARefusal_ThrowsItsCode_AndASentenceOfAnotherModuleIsNotTakenForOne()
    {
        _privacy.RequestDataExportAsync(Actor.Value, Arg.Any<CancellationToken>()).Returns(PrivacyRequestResult.Fail("privacy.request_already_pending"));
        _privacy.RequestDataCorrectionAsync(Actor.Value, "Words", Arg.Any<CancellationToken>()).Returns(PrivacyRequestResult.Fail("Too many messages."));
        var client = new MyPrivacyClient(_privacy);

        Assert.Equal("privacy.request_already_pending", (await Assert.ThrowsAsync<InvalidOperationException>(() => client.RequestCopyAsync(Actor, CancellationToken.None))).Message);
        Assert.Equal("privacy.correction_not_sent", (await Assert.ThrowsAsync<InvalidOperationException>(() => client.CorrectAsync(Actor, "Words", CancellationToken.None))).Message);
    }
}
