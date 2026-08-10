using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Privacy;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #3855 — canon: docs/ui/pages/data-deletion/spec.md. The page has two states decided by ?code, and the
// unknown-code case is a normal outcome rather than an error — a signed callback naming no local account
// still mints a code on purpose, so that "already deleted" and "never existed" read identically and the
// callback cannot be used as an account-existence oracle.
public sealed class DataDeletionPageTests : FlowOSTestContext
{
    [Fact]
    public void WithoutACode_ShowsInstructionsForBothRoutesIn_AndNoStatusBlock()
    {
        WireUp(null);

        var cut = Render<DataDeletionPage>();

        Assert.Empty(cut.FindAll(".dd-status"));
        Assert.Single(cut.FindAll(".dd-how"));

        // The Facebook-only route is the whole reason this page is anonymous: without it the instruction
        // is "open your account settings", which that person cannot do.
        Assert.Contains("Facebook", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.Single(cut.FindAll("a[href='/privacy']"));
    }

    [Fact]
    public void WithACodeForAnOpenRequest_ReportsItRecorded()
    {
        var requestId = Guid.NewGuid();
        WireUp(new PrivacyRequestStatusDto("AccountDeletion", "Requested", DateTimeOffset.UtcNow));
        Navigate(requestId);

        var cut = Render<DataDeletionPage>();

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".dd-note--ok"));
            Assert.Empty(cut.FindAll(".dd-note--error"));
        });
    }

    [Fact]
    public void WithAnUnknownCode_SaysSoPlainly_AndIsNotAnErrorState()
    {
        WireUp(null);
        Navigate(Guid.NewGuid());

        var cut = Render<DataDeletionPage>();

        cut.WaitForAssertion(() =>
        {
            // A neutral note, not the error tone: an unresolvable code is the expected outcome for a large
            // share of real callbacks, and dressing it as a failure would tell the reader something false.
            Assert.Single(cut.FindAll(".dd-note"));
            Assert.Empty(cut.FindAll(".dd-note--error"));
            Assert.Empty(cut.FindAll(".dd-note--ok"));
        });
    }

    // A code that is not a Guid is a typo, and must land on the same honest answer rather than throwing.
    [Fact]
    public void WithACodeThatIsNotAGuid_FallsBackToTheSameHonestAnswer()
    {
        WireUp(null);
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("http://localhost/data-deletion?code=not-a-guid");

        var cut = Render<DataDeletionPage>();

        Assert.Single(cut.FindAll(".dd-note"));
        Assert.Empty(cut.FindAll(".dd-note--error"));
    }

    // The instructions stay on screen in every state — someone who cannot read their status still needs
    // to know how to ask.
    [Fact]
    public void TheInstructionsSurviveEveryStatusState()
    {
        WireUp(null);
        Navigate(Guid.NewGuid());

        var cut = Render<DataDeletionPage>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".dd-how")));
    }

    private void Navigate(Guid code)
        => Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"http://localhost/data-deletion?code={code:N}");

    private void WireUp(PrivacyRequestStatusDto? status)
        => Services.AddSingleton<IPrivacyRequestClient>(new FakeClient(status));

    private sealed class FakeClient(PrivacyRequestStatusDto? status) : IPrivacyRequestClient
    {
        public Task<PrivacyRequestStatusDto?> FindRequestByIdAsync(Guid requestId, CancellationToken ct)
            => Task.FromResult(status);

        public Task<IReadOnlyList<PrivacyRequestDto>> GetMyRequestsAsync(Guid actorId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<PrivacyRequestDto>>([]);

        public Task<PrivacyRequestResult> RequestDataExportAsync(Guid actorId, CancellationToken ct)
            => throw new NotSupportedException("the anonymous page never mutates");

        public Task<PrivacyRequestResult> RequestAccountDeletionAsync(Guid actorId, CancellationToken ct)
            => throw new NotSupportedException("the anonymous page never mutates");
    }
}
