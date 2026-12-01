// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Pages.Platform.Home;
using FlowOS.Web.Platform;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// «Потребує уваги» (#7553, D34-O1). The assertions a screenshot cannot make: the order is by term and harm, a queue that is known to be
/// empty is not a row, one that could not be counted IS a row (not a zero), and no row names a person.
/// </summary>
public sealed class PlatformAttentionListTests : FlowOSTestContext
{
    private readonly IPlatformWorkQueueClient _queues = Substitute.For<IPlatformWorkQueueClient>();
    private readonly FakeAttentionClient _attention = new();

    public PlatformAttentionListTests()
    {
        Services.AddSingleton(_queues);
        Services.AddSingleton<IPlatformAttentionClient>(_attention);
        Quiet();
    }

    private void Quiet()
    {
        _queues.CountPrivacyRequestsAsync(default).ReturnsForAnyArgs(new PlatformQueueCount(0, 0));
        _queues.CountStuckOutboxMessagesAsync(default).ReturnsForAnyArgs(new PlatformQueueCount(0, null));
        _queues.CountFeedbackAsync(default).ReturnsForAnyArgs(new PlatformQueueCount(0, null));
        _queues.CountConversionLeadsAsync(default).ReturnsForAnyArgs(new PlatformQueueCount(0, null));
    }

    [Fact]
    public void Rows_AreOrderedByTermAndHarm_WhateverTheirCounts()
    {
        _queues.CountConversionLeadsAsync(default).ReturnsForAnyArgs(new PlatformQueueCount(30, null));
        _queues.CountFeedbackAsync(default).ReturnsForAnyArgs(new PlatformQueueCount(20, null));
        _attention.Spaces = OperabilitySection<int>.Ok(4);
        _attention.Delivery = OperabilitySection<int>.Ok(2);
        _queues.CountPrivacyRequestsAsync(default).ReturnsForAnyArgs(new PlatformQueueCount(1, 1));

        var cut = Render<PlatformAttentionList>();

        cut.WaitForAssertion(() => Assert.Equal(5, cut.FindAll(".pa-row").Count));
        var hrefs = cut.FindAll(".pa-act").Select(a => a.GetAttribute("href")).ToList();
        Assert.Equal(
            ["/platform/privacy-requests", "/platform/notifications", "/platform/studios", "/platform/feedback", "/platform/conversion-leads"],
            hrefs);
    }

    [Fact]
    public void AQueueKnownToBeEmpty_IsNotARow_AndNothingWaitingSaysSo()
    {
        var cut = Render<PlatformAttentionList>();

        cut.WaitForAssertion(() => Assert.Contains("pa-none", cut.Markup));
        Assert.Empty(cut.FindAll(".pa-row"));
        Assert.Contains("· 0", cut.Find(".pa-title").TextContent);
    }

    [Fact]
    public void ACountThatCouldNotBeMade_IsARowWithItsOwnDot_NotAZero_AndTheTitleSaysSo()
    {
        _attention.Delivery = OperabilitySection<int>.Unknown();
        _queues.CountFeedbackAsync(default).ReturnsForAnyArgs(new PlatformQueueCount(3, null));

        var cut = Render<PlatformAttentionList>();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".pa-row").Count));
        var rows = cut.FindAll(".pa-row");
        Assert.Contains("data-tone=\"unknown\"", rows[0].InnerHtml);
        Assert.Contains("data-tone=\"green\"", rows[1].InnerHtml);
        Assert.Contains("· 1", cut.Find(".pa-title").TextContent);
        Assert.Contains("button", rows[0].InnerHtml);
    }

    [Fact]
    public void AnOverduePrivacyRequest_IsRed_AndSaysHowManyAreOverdue()
    {
        _queues.CountPrivacyRequestsAsync(default).ReturnsForAnyArgs(new PlatformQueueCount(3, 1));

        var cut = Render<PlatformAttentionList>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pa-row")));
        var row = cut.Find(".pa-row");
        Assert.Contains("data-tone=\"red\"", row.InnerHtml);
        Assert.Contains("3", row.QuerySelector(".pa-sub")!.TextContent);
        Assert.Contains("1", row.QuerySelector(".pa-sub")!.TextContent);
    }

    [Fact]
    public void ACappedQueue_PrintsALowerBound_NotACompleteCount()
    {
        _queues.CountFeedbackAsync(default).ReturnsForAnyArgs(new PlatformQueueCount(200, null, IsLowerBound: true));

        var cut = Render<PlatformAttentionList>();

        cut.WaitForAssertion(() => Assert.Contains("200+", cut.Markup));
    }

    [Fact]
    public void NoRowNamesAPerson()
    {
        _queues.CountPrivacyRequestsAsync(default).ReturnsForAnyArgs(new PlatformQueueCount(2, 1));
        _attention.Delivery = OperabilitySection<int>.Ok(5);
        _attention.Spaces = OperabilitySection<int>.Ok(1);

        var cut = Render<PlatformAttentionList>();

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".pa-row").Count));
        Assert.DoesNotContain("@", cut.Markup);
        Assert.DoesNotContain("+380", cut.Markup);
        Assert.DoesNotContain("Ірина", cut.Markup);
        Assert.DoesNotContain("«", cut.FindAll(".pa-name").Select(n => n.TextContent).First());
    }

    internal sealed class FakeAttentionClient : IPlatformAttentionClient
    {
        public OperabilitySection<int> Delivery { get; set; } = OperabilitySection<int>.Ok(0);

        public OperabilitySection<int> Spaces { get; set; } = OperabilitySection<int>.Ok(0);

        public Task<OperabilitySection<int>> GetDeliveryFailuresAsync(CancellationToken cancellationToken) => Task.FromResult(Delivery);

        public Task<OperabilitySection<int>> GetSuspendedSpacesAsync(CancellationToken cancellationToken) => Task.FromResult(Spaces);
    }
}
