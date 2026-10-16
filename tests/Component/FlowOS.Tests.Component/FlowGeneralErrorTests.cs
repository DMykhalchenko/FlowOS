using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// #7651 — the general submit-error plate (DEC-348 item 5 / D45-V7): message + TraceId + a retry that re-runs the
// same submit, and does not double-submit while busy.
public sealed class FlowGeneralErrorTests : FlowOSTestContext
{
    [Fact]
    public void Renders_AsAlert_WithDefaultMessage_AndRetryLabel()
    {
        var cut = Render<FlowGeneralError>();

        Assert.NotNull(cut.Find("[role=alert]"));
        Assert.False(string.IsNullOrWhiteSpace(cut.Find(".fge-msg").TextContent));
        Assert.False(string.IsNullOrWhiteSpace(cut.Find(".fge-retry").TextContent));
    }

    [Fact]
    public void ShowsTraceId_OnlyWhenGiven()
    {
        Assert.Empty(Render<FlowGeneralError>().FindAll(".fge-trace"));

        var cut = Render<FlowGeneralError>(ps => ps.Add(p => p.TraceId, "9f3c2a71"));

        Assert.Equal("9f3c2a71", cut.Find(".fge-trace-id").TextContent);
    }

    [Fact]
    public void Retry_FiresOnRetry()
    {
        var retried = 0;
        var cut = Render<FlowGeneralError>(ps => ps
            .Add(p => p.OnRetry, EventCallback.Factory.Create(this, () => retried++)));

        cut.Find(".fge-retry").Click();

        Assert.Equal(1, retried);
    }

    [Fact]
    public void Retry_WhileBusy_IsIgnored_AndMarkedAriaBusy()
    {
        var retried = 0;
        var cut = Render<FlowGeneralError>(ps => ps
            .Add(p => p.Busy, true)
            .Add(p => p.OnRetry, EventCallback.Factory.Create(this, () => retried++)));

        var retry = cut.Find(".fge-retry");
        retry.Click();

        Assert.Equal("true", retry.GetAttribute("aria-busy"));
        Assert.Equal(0, retried);
    }

    [Fact]
    public void MessageAndRetryText_Override_TheDefaults()
    {
        var cut = Render<FlowGeneralError>(ps => ps
            .Add(p => p.Message, "Немає зв'язку")
            .Add(p => p.RetryText, "Ще раз"));

        Assert.Equal("Немає зв'язку", cut.Find(".fge-msg").TextContent);
        Assert.Equal("Ще раз", cut.Find(".fge-retry").TextContent.Trim());
    }
}
