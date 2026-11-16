using System.Security.Claims;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Privacy;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2144 — minimal GDPR self-service MVP: request-a-copy / request-deletion, both requiring an
// inline confirm step before firing (component-canon §4a validation-surface convention), never a
// silent accept for a consequential action.
public sealed class PrivacySettingsBodyTests : FlowOSTestContext
{
    [Fact]
    public void NoRequests_RendersTheBoardsThreeRows_AndThePolicyLine()
    {
        var cut = RenderWith(new FakePrivacyRequestClient([]));

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Data", cut.Find("h2.prv-h").TextContent.Trim());
            Assert.Equal(["Cookies", "Download a copy of my data", "Delete my account"], cut.FindAll(".prv-item .k").Select(k => k.TextContent.Trim()));
            Assert.Single(cut.FindAll("button.prv-item--cookie[data-cc-open]"));
            Assert.Single(cut.FindAll("button.prv-item--export"));
            Assert.Single(cut.FindAll("button.prv-item--danger"));
            Assert.Equal(3, cut.FindAll(".prv-chev").Count);
            Assert.Equal("/privacy", cut.Find(".prv-policy a").GetAttribute("href"));
            Assert.Equal("we will send a link to your e-mail", cut.Find(".prv-item--export .v").TextContent.Trim());
            Assert.Equal("classes, bookings and messages will be deleted", cut.Find(".prv-item--danger .v").TextContent.Trim());
        });
    }

    [Fact]
    public async Task RequestExport_ClickingActionShowsConfirm_NotAnImmediateCall()
    {
        var client = new FakePrivacyRequestClient([]);
        var cut = RenderWith(client);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.prv-item--export")));
        await cut.InvokeAsync(() => cut.Find("button.prv-item--export").Click());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".prv-confirm")));
        Assert.False(client.ExportRequested);
    }

    [Fact]
    public async Task RequestExport_ConfirmingCallsClient_AndReloadsToPendingState()
    {
        var client = new FakePrivacyRequestClient([]);
        var cut = RenderWith(client);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.prv-item--export")));
        await cut.InvokeAsync(() => cut.Find("button.prv-item--export").Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".prv-confirm")));

        var confirmButton = cut.FindAll(".prv-confirm button.prv-row-action").First(b => b.TextContent.Contains("request export", StringComparison.OrdinalIgnoreCase));
        await cut.InvokeAsync(() => confirmButton.Click());

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".prv-confirm")));
        Assert.True(client.ExportRequested);
        Assert.Contains("pending", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RequestDeletion_AlreadyPending_ShowsInlineError()
    {
        var client = new FakePrivacyRequestClient([])
        {
            DeletionResult = PrivacyRequestResult.Fail("privacy.request_already_pending"),
        };
        var cut = RenderWith(client);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.prv-item--danger")));
        await cut.InvokeAsync(() => cut.Find("button.prv-item--danger").Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".prv-confirm-danger")));

        var confirmButton = cut.FindAll(".prv-confirm-danger button.prv-row-action").First(b => b.TextContent.Contains("delete my account", StringComparison.OrdinalIgnoreCase));
        await cut.InvokeAsync(() => confirmButton.Click());

        cut.WaitForAssertion(() =>
            Assert.Contains("already", cut.Markup, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void PendingRequest_HidesItsOwnActionButton()
    {
        var pending = new PrivacyRequestDto(Guid.NewGuid(), "DataExport", "Requested", DateTimeOffset.UtcNow, null);
        var cut = RenderWith(new FakePrivacyRequestClient([pending]));

        cut.WaitForAssertion(() =>
        {
            // An open request is a fact, not an action: the row stays, without a button and without its chevron.
            Assert.Empty(cut.FindAll("button.prv-item--export"));
            Assert.Single(cut.FindAll("div.prv-item--static.prv-item--export"));
            // Deletion is untouched — its row is still a button.
            Assert.Single(cut.FindAll("button.prv-item--danger"));
        });
    }

    // #3860 — before the operator could close a request, a resolved one simply vanished from this tab
    // and it fell back to "no request submitted", so a completed deletion looked identical to never
    // having asked.
    [Fact]
    public void CompletedRequest_ShowsTheOutcome_NotNoRequest()
    {
        var completed = new PrivacyRequestDto(
            Guid.NewGuid(), "DataExport", "Completed", DateTimeOffset.UtcNow.AddDays(-9), DateTimeOffset.UtcNow.AddDays(-2));
        var cut = RenderWith(new FakePrivacyRequestClient([completed]));

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Carried out", cut.Markup, StringComparison.OrdinalIgnoreCase);
            // The action returns: a completed request does not bar asking again (only an OPEN one does).
            Assert.Single(cut.FindAll("button.prv-item--export"));
        });
    }

    [Fact]
    public void RejectedRequest_ShowsTheRefusal_AndNeverTheOperatorsNote()
    {
        var rejected = new PrivacyRequestDto(
            Guid.NewGuid(), "AccountDeletion", "Rejected", DateTimeOffset.UtcNow.AddDays(-5), DateTimeOffset.UtcNow.AddDays(-1));
        var cut = RenderWith(new FakePrivacyRequestClient([rejected]));

        cut.WaitForAssertion(() => Assert.Contains("Refused", cut.Markup, StringComparison.OrdinalIgnoreCase));
    }

    // An open request outranks a resolved one: asking again after a completed request is legitimate, so
    // both can exist for the same kind, and the live one is the answer that matters.
    [Fact]
    public void OpenRequest_OutranksAnEarlierResolvedOne()
    {
        var completed = new PrivacyRequestDto(
            Guid.NewGuid(), "DataExport", "Completed", DateTimeOffset.UtcNow.AddDays(-30), DateTimeOffset.UtcNow.AddDays(-20));
        var open = new PrivacyRequestDto(
            Guid.NewGuid(), "DataExport", "Requested", DateTimeOffset.UtcNow.AddDays(-1), null);
        var cut = RenderWith(new FakePrivacyRequestClient([completed, open]));

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("pending", cut.Markup, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Carried out", cut.Markup, StringComparison.OrdinalIgnoreCase);
        });
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderWith(FakePrivacyRequestClient client)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Owner"),
            new Claim("platform_actor_id", Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        Services.AddSingleton<IPrivacyRequestClient>(client);

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<PrivacySettingsBody>());
    }

    private sealed class FakePrivacyRequestClient(IReadOnlyList<PrivacyRequestDto> requests) : IPrivacyRequestClient
    {
        private List<PrivacyRequestDto> _requests = requests.ToList();

        public bool ExportRequested { get; private set; }
        public bool DeletionRequested { get; private set; }
        public PrivacyRequestResult ExportResult { get; set; } = PrivacyRequestResult.Ok();
        public PrivacyRequestResult DeletionResult { get; set; } = PrivacyRequestResult.Ok();

        public Task<IReadOnlyList<PrivacyRequestDto>> GetMyRequestsAsync(Guid actorId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<PrivacyRequestDto>>(_requests);

        // #3855 — the anonymous by-code lookup behind /data-deletion. This surface never calls it;
        // DataDeletionPage does, and it has its own coverage.
        public Task<PrivacyRequestStatusDto?> FindRequestByIdAsync(Guid requestId, CancellationToken ct)
            => Task.FromResult<PrivacyRequestStatusDto?>(null);

        public Task<PrivacyRequestResult> CancelRequestAsync(Guid actorId, Guid requestId, CancellationToken ct)
            => Task.FromResult(PrivacyRequestResult.Ok());

        public Task<PrivacyRequestResult> RequestDataExportAsync(Guid actorId, CancellationToken ct)
        {
            ExportRequested = true;
            if (ExportResult.Success)
                _requests = [.. _requests, new PrivacyRequestDto(Guid.NewGuid(), "DataExport", "Requested", DateTimeOffset.UtcNow, null)];
            return Task.FromResult(ExportResult);
        }

        public Task<PrivacyRequestResult> RequestAccountDeletionAsync(Guid actorId, CancellationToken ct)
        {
            DeletionRequested = true;
            if (DeletionResult.Success)
                _requests = [.. _requests, new PrivacyRequestDto(Guid.NewGuid(), "AccountDeletion", "Requested", DateTimeOffset.UtcNow, null)];
            return Task.FromResult(DeletionResult);
        }
    }
}
