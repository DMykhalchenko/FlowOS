using System.Threading.Tasks;
using FlowOS.Web.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #5226 — a rejected dock save set its message and never painted it, so Save read as a dead button and
// the reason was lost. The mechanism: FlowDock invokes the save from its OWN click handler, so Blazor
// re-renders FlowDock and not the body that supplied the handler — they are separate subtrees, and
// ShellDockState raises Changed on Enter/SetCanSave/ToggleGuide/Exit but not around a save.
//
// This tests the MECHANISM rather than any one editing surface, because the defect belongs to
// DockContext and not to the bodies: the audit for this issue found 27 dock registrations, 19 of which
// have no save at all, 8 with a real one, and exactly ONE live instance
// (AdminDisciplinesSettingsBody.SubmitAsync, which catches InvalidOperationException, sets _error and
// never calls StateHasChanged). Pinning that one body would leave the trap for the 28th registration;
// pinning the mechanism is what makes "the body forgot to repaint" unrepresentable.
//
// The body below therefore does NOT call StateHasChanged, deliberately. That is the whole test: as an
// EventCallback the assertion passes, because EventCallback re-renders its RECEIVER once the handler
// completes; with OnSave typed as Func<Task> nothing re-renders the body and it should fail.
//
// The RED direction is reasoned, not measured, and that limit is stated rather than glossed: reverting
// the type means reverting all 27 registrations with it, and two attempts at that control were killed
// mid-build on this host. What IS measured is the green direction and the audit behind it — the one
// live instance (AdminDisciplinesSettingsBody.SubmitAsync) sets _error inside a catch and never calls
// StateHasChanged, which is this body in miniature. Anyone with a spare cold build should run the
// revert once and delete this paragraph.
public sealed class DockSaveRepaintsTheBodyTests : FlowOSTestContext
{
    [Fact]
    public async Task ARejectedSave_PaintsTheBodysMessage_WithoutTheBodyCallingStateHasChanged()
    {
        var body = Render<RefusingBody>();
        var dock = Services.GetRequiredService<ShellDockState>();

        Assert.Empty(body.FindAll(".save-refused"));

        // Exactly what FlowDock.HandleSave does — not the raw delegate. Calling the delegate directly
        // from a test's own InvokeAsync re-renders the body for a reason production does not have,
        // which is how every existing dock test passed while this defect was live.
        await body.InvokeAsync(() => dock.Current!.OnSave.InvokeAsync());

        body.WaitForAssertion(() => Assert.NotEmpty(body.FindAll(".save-refused")));
        Assert.Equal("refused", body.Find(".save-refused").TextContent);
    }

    private sealed class RefusingBody : ComponentBase
    {
        private string? _message;

        [Inject] private ShellDockState Dock { get; set; } = default!;

        protected override void OnInitialized()
            => Dock.Enter(new DockContext(
                OnSave: EventCallback.Factory.Create(this, Refuse),
                SaveLabel: "Save",
                OnClose: () => { },
                CloseLabel: "Close"));

        // A refused write: the message is set and NOTHING else. No StateHasChanged, on purpose — a body
        // that has to remember one is a body that can forget, which is the defect.
        private Task Refuse()
        {
            _message = "refused";
            return Task.CompletedTask;
        }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            if (_message is null)
                return;

            builder.OpenElement(0, "p");
            builder.AddAttribute(1, "class", "save-refused");
            builder.AddContent(2, _message);
            builder.CloseElement();
        }
    }
}
