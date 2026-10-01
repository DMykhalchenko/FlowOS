using Bunit;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #6726 — WaitlistDetail follows the detail-sheet grammar (docs/ui/components/DetailSheet/spec.md): the queue state is
// the badge row, not the hero's sub-line; date and time are two labelled facts.
public sealed class WaitlistDetailTests : FlowOSTestContext
{
    public WaitlistDetailTests() => Services.AddScoped(_ => Substitute.For<IWaitlistClient>());

    private IRenderedComponent<WaitlistDetail> RenderDetail(string status, DateTimeOffset? classStart)
    {
        return Render<WaitlistDetail>(p => p
            .Add(c => c.Entry, new WaitlistRowView(
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Daria Koval", "Vinyasa", classStart,
                status, 2, DateTimeOffset.UtcNow.AddDays(-1)))
            .Add(c => c.TenantId, Guid.NewGuid()));
    }

    [Theory]
    [InlineData("Queued", "wait")]
    [InlineData("Promoted", "ok")]
    [InlineData("Removed", "term")]
    public void QueueState_IsTheOneBadge_ToneFollowingTheState(string status, string tone)
    {
        var cut = RenderDetail(status, DateTimeOffset.UtcNow.AddDays(2));

        var badge = Assert.Single(cut.FindAll(".wld-badge"));
        Assert.Contains($"wld-badge--{tone}", badge.ClassList);
        Assert.Empty(cut.FindAll(".wld-hero-sub"));
    }

    [Fact]
    public void AnUnknownStatus_DrawsNoBadge_NotTheResourceKey()
    {
        var cut = RenderDetail("Frozen", DateTimeOffset.UtcNow.AddDays(2));

        Assert.Empty(cut.FindAll(".wld-badge"));
        Assert.DoesNotContain("WaitlistStatus", cut.Markup);
    }

    [Fact]
    public void DateAndTime_AreTwoLabelledFacts_AndAbsentWhenTheClassStartIsUnknown()
    {
        var known = RenderDetail("Queued", DateTimeOffset.UtcNow.AddDays(2));
        var unknown = RenderDetail("Queued", null);

        Assert.Equal(3, known.FindAll(".wld-row").Count);
        Assert.Single(unknown.FindAll(".wld-row"));
        Assert.Empty(known.FindAll(".wld-row-ic"));
    }
}
