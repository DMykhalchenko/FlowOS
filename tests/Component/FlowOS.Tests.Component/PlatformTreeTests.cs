using FlowOS.Web.Components.Layout;
using FlowOS.Web.Platform;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>The operator tree of the /platform frame (#8400), against the board PlatformOverview.</summary>
public sealed class PlatformTreeTests : FlowOSTestContext
{
    private readonly FakeQueues _queues = new();

    public PlatformTreeTests()
    {
        Services.AddSingleton<IPlatformWorkQueueClient>(_queues);
    }

    [Fact]
    public void DrawsSixGroupsAndFifteenRows()
    {
        var cut = Render<PlatformTree>();

        Assert.Equal(6, cut.FindAll(".ptr-heading").Count);
        Assert.Equal(15, cut.FindAll(".ptr-row").Count);
    }

    [Theory]
    [InlineData("/platform/users", "/platform/users")]
    [InlineData("/platform/legal/abc", "/platform/legal")]
    [InlineData("/platform", "/platform")]
    public void MarksTheOpenPage(string path, string expectedHref)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(path);

        var cut = Render<PlatformTree>();

        var active = cut.FindAll(".ptr-row.is-active");
        Assert.Equal(expectedHref, Assert.Single(active).GetAttribute("href"));
    }

    [Fact]
    public void Overview_IsNotMarked_OnAnotherPage()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/platform/audit");

        var cut = Render<PlatformTree>();

        Assert.DoesNotContain(cut.FindAll(".ptr-row.is-active"), r => r.GetAttribute("href") == "/platform");
    }

    [Fact]
    public void ACounter_IsDrawnOnlyWhereACountIsKnownAndAboveZero()
    {
        _queues.Privacy = new PlatformQueueCount(2, 0);
        _queues.Leads = new PlatformQueueCount(0, 0);
        _queues.Feedback = PlatformQueueCount.Unknown;
        _queues.Outbox = new PlatformQueueCount(3, null);

        var cut = Render<PlatformTree>();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ptr-count").Count));
        Assert.Contains("2", cut.Find("a[href='/platform/privacy-requests'] .ptr-count").TextContent);
        Assert.Empty(cut.FindAll("a[href='/platform/conversion-leads'] .ptr-count"));
        Assert.Empty(cut.FindAll("a[href='/platform/feedback'] .ptr-count"));
    }

    [Fact]
    public void RedIsForTheLegalRowAndDeliveryFailuresOnly()
    {
        _queues.Privacy = new PlatformQueueCount(2, 0);
        _queues.Leads = new PlatformQueueCount(4, 0);
        _queues.Outbox = new PlatformQueueCount(1, null);

        var cut = Render<PlatformTree>();

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".ptr-count").Count));
        Assert.Contains("is-alert", cut.Find("a[href='/platform/privacy-requests'] .ptr-count").ClassName);
        Assert.Contains("is-alert", cut.Find("a[href='/platform/outbox'] .ptr-count").ClassName);
        Assert.DoesNotContain("is-alert", cut.Find("a[href='/platform/conversion-leads'] .ptr-count").ClassName);
    }

    private sealed class FakeQueues : IPlatformWorkQueueClient
    {
        public PlatformQueueCount Privacy { get; set; } = PlatformQueueCount.Unknown;
        public PlatformQueueCount Leads { get; set; } = PlatformQueueCount.Unknown;
        public PlatformQueueCount Feedback { get; set; } = PlatformQueueCount.Unknown;
        public PlatformQueueCount Outbox { get; set; } = PlatformQueueCount.Unknown;

        public Task<PlatformQueueCount> CountAppReviewsAsync(CancellationToken cancellationToken) => Task.FromResult(PlatformQueueCount.Unknown);

        public Task<PlatformQueueCount> CountPrivacyRequestsAsync(CancellationToken cancellationToken) => Task.FromResult(Privacy);

        public Task<PlatformQueueCount> CountConversionLeadsAsync(CancellationToken cancellationToken) => Task.FromResult(Leads);

        public Task<PlatformQueueCount> CountFeedbackAsync(CancellationToken cancellationToken) => Task.FromResult(Feedback);

        public Task<PlatformQueueCount> CountStuckOutboxMessagesAsync(CancellationToken cancellationToken) => Task.FromResult(Outbox);
    }
}
