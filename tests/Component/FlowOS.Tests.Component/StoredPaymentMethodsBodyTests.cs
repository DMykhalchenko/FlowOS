using System.Security.Claims;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Payments;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2364/DEC-067 — the «Оплата» body lists the student's own Active stored cards with a per-card
// inline-confirm revoke (component-canon §2/§3/§4, the twin of PrivacySettingsBody). Only masked
// display renders — never a token or provider identifier (the DTO carries none). Revoking the last
// card returns the panel to the empty state.
public sealed class StoredPaymentMethodsBodyTests : FlowOSTestContext
{
    private static StoredPaymentMethodDto Card(string last4) => new(
        Guid.NewGuid(), Guid.NewGuid(), "Monobank", "Visa", last4, null, null, "Active", DateTimeOffset.UtcNow);

    [Fact]
    public void WithMethods_RendersRowPerCard_WithMaskedTitle_NoPanelCards()
    {
        var cut = RenderWith(new FakeStudentPaymentMethodsClient([Card("4242"), Card("1902")]));

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(2, cut.FindAll(".spm-rows .spm-row").Count);
            Assert.Empty(cut.FindAll(".flow-panel"));
            Assert.Contains("Visa •••• 4242", cut.Markup);
        });
    }

    [Fact]
    public void ACardWithNoMask_ShowsTheBrandAlone_NotInventedDigits()
    {
        var cut = RenderWith(new FakeStudentPaymentMethodsClient([Card("")]));

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".spm-rows .spm-row"));
            Assert.Equal("Visa", cut.Find(".spm-row .k").TextContent.Trim());
            Assert.DoesNotContain("••••", cut.Markup);
        });
    }

    [Fact]
    public void NoMethods_RendersEmptyMessage()
    {
        var cut = RenderWith(new FakeStudentPaymentMethodsClient([]));

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".spm-rows .spm-row"));
            Assert.NotEmpty(cut.FindAll(".fes"));  // empty state is FlowEmptyState now (#2900)
        });
    }

    [Fact]
    public async Task Revoke_ConfirmFlow_CallsClient_AndRemovesRow()
    {
        var client = new FakeStudentPaymentMethodsClient([Card("4242")]);
        var cut = RenderWith(client);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".spm-rows .spm-row")));

        // First «Відкликати» opens the inline confirm surface.
        var revokeButton = cut.Find(".spm-row .spm-row-action.destructive");
        await cut.InvokeAsync(() => revokeButton.Click());
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".spm-confirm")));

        // Confirming fires the revoke; the list re-fetches without the revoked card.
        var confirmButton = cut.FindAll(".spm-confirm .spm-row-action.destructive")[0];
        await cut.InvokeAsync(() => confirmButton.Click());

        cut.WaitForAssertion(() =>
        {
            Assert.True(client.RevokeCalled);
            Assert.Empty(cut.FindAll(".spm-rows .spm-row"));
            Assert.NotEmpty(cut.FindAll(".fes"));  // empty state is FlowEmptyState now (#2900)
        });
    }

    [Fact]
    public async Task Revoke_Cancel_LeavesRowInPlace_NoClientCall()
    {
        var client = new FakeStudentPaymentMethodsClient([Card("4242")]);
        var cut = RenderWith(client);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".spm-rows .spm-row")));

        await cut.InvokeAsync(() => cut.Find(".spm-row .spm-row-action.destructive").Click());
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".spm-confirm")));

        var cancelButton = cut.Find(".spm-confirm .spm-row-action:not(.destructive)");
        await cut.InvokeAsync(() => cancelButton.Click());

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".spm-confirm"));
            Assert.Single(cut.FindAll(".spm-rows .spm-row"));
        });
        Assert.False(client.RevokeCalled);
    }

    [Fact]
    public async Task Revoke_ClientThrows_ShowsInlineError_KeepsRow()
    {
        var client = new FakeStudentPaymentMethodsClient([Card("4242")]) { ThrowOnRevoke = true };
        var cut = RenderWith(client);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".spm-rows .spm-row")));

        await cut.InvokeAsync(() => cut.Find(".spm-row .spm-row-action.destructive").Click());
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".spm-confirm")));

        var confirmButton = cut.FindAll(".spm-confirm .spm-row-action.destructive")[0];
        await cut.InvokeAsync(() => confirmButton.Click());

        cut.WaitForAssertion(() =>
        {
            // The failure surfaces as the inline error, not an uncaught circuit teardown; the card stays.
            Assert.NotEmpty(cut.FindAll("p.flow-inline-message-error"));
            Assert.Single(cut.FindAll(".spm-rows .spm-row"));
        });
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderWith(FakeStudentPaymentMethodsClient client)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Student"),
            new Claim("tenant_id", Guid.NewGuid().ToString()),
            new Claim("platform_actor_id", Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        Services.AddSingleton<IStudentPaymentMethodsClient>(client);

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<StoredPaymentMethodsBody>());
    }

    private sealed class FakeStudentPaymentMethodsClient(IReadOnlyList<StoredPaymentMethodDto> methods) : IStudentPaymentMethodsClient
    {
        private List<StoredPaymentMethodDto> _methods = methods.ToList();

        public bool RevokeCalled { get; private set; }
        public bool ThrowOnRevoke { get; init; }

        public Task<bool> HasStoredPaymentMethodsAsync(Guid tenantId, Guid actorId, CancellationToken ct)
            => Task.FromResult(_methods.Count > 0);

        public Task<IReadOnlyList<StoredPaymentMethodDto>> GetStoredMethodsAsync(Guid tenantId, Guid actorId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<StoredPaymentMethodDto>>(_methods);

        public Task<bool> RevokeStoredMethodAsync(Guid tenantId, Guid actorId, Guid methodId, CancellationToken ct)
        {
            RevokeCalled = true;
            if (ThrowOnRevoke)
                throw new InvalidOperationException("boom");
            var before = _methods.Count;
            _methods = _methods.Where(m => m.Id != methodId).ToList();
            return Task.FromResult(_methods.Count < before);
        }
    }
}
