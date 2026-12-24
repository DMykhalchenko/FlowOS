// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Tests.Component;

// #13404: a swipe, a scrim tap and Escape all ask the owner to close. The owner may keep the sheet up (a save in flight), so the next gesture has to ask again;
// only a gesture made while the first request is still running is dropped.
public sealed class FlowSheetCloseRequestTests : FlowOSTestContext
{
    private IRenderedComponent<FlowSheetPanel> RenderPanel(Func<Task> onClose) => Render<FlowSheetPanel>(p => p
        .Add(c => c.Label, "Test sheet")
        .Add(c => c.OnClose, onClose));

    [Fact]
    public async Task ARefusedClose_DoesNotStopTheNextGesture()
    {
        var requests = 0;
        var cut = RenderPanel(() =>
        {
            requests++;
            return Task.CompletedTask;
        });

        await cut.Find(".fsh-scrim").ClickAsync();
        await cut.Find(".fsh-sheet").KeyDownAsync("Escape");
        await cut.InvokeAsync(cut.Instance.SwipeClose);

        Assert.Equal(3, requests);
    }

    [Fact]
    public async Task AGestureWhileTheCloseIsStillRunning_IsDropped()
    {
        var requests = 0;
        var running = new TaskCompletionSource();
        var cut = RenderPanel(() =>
        {
            requests++;
            return running.Task;
        });

        var first = cut.Find(".fsh-scrim").ClickAsync();
        await cut.InvokeAsync(cut.Instance.SwipeClose);
        running.SetResult();
        await first;

        Assert.Equal(1, requests);
    }
}
