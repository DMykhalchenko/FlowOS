using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Telegram;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2193 (forms canon Slice A) — TelegramSettingsBody rides the flat/line canon (component-canon
// §1.3/§2/§4a): tonal-hairline sections + key/value status line-rows + a FlowLineField token field,
// no boxed .flow-panel form cards (the twin of the DONE StudioSettingsBody).
public sealed class TelegramSettingsBodyTests : FlowOSTestContext
{
    [Fact]
    public void NotConnected_RendersFlatSections_WithLineFieldTokenAndNoPanelCards()
    {
        var cut = RenderWith(new TelegramBotStatusDto(false, null, null, "NotConfigured"));

        cut.WaitForAssertion(() =>
        {
            // Flat tonal-hairline sections, no boxed form cards.
            Assert.NotEmpty(cut.FindAll("section.tsb-grp"));
            Assert.Empty(cut.FindAll(".flow-panel"));      // no boxed panels (forbidden alert not shown)
            // Token field is a canon FlowLineField (.lf), not a boxed FlowInput.
            Assert.Single(cut.FindAll(".tsb-grp .lf input.lf-input"));
        });
    }

    [Fact]
    public void Connected_RendersStatusLineRows_AndDisconnect_NoConnectField()
    {
        var cut = RenderWith(new TelegramBotStatusDto(true, "flow_bot", "https://x/hook", "Connected"));

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".tsb-rows .tsb-row"));   // key/value status line-rows
            Assert.Empty(cut.FindAll(".flow-panel"));
            Assert.Empty(cut.FindAll("input.lf-input"));          // connected → no connect field
        });
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderWith(TelegramBotStatusDto status)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Owner"),
            new Claim("tenant_id", Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        Services.AddSingleton<ITelegramAdminClient>(new FakeTelegramAdminClient(status));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<TelegramSettingsBody>());
    }

    private sealed class FakeTelegramAdminClient(TelegramBotStatusDto status) : ITelegramAdminClient
    {
        public Task<TelegramBotStatusDto> GetStatusAsync(TenantId tenantId, string webhookBaseUrl, CancellationToken cancellationToken)
            => Task.FromResult(status);

        public Task<ConnectTelegramBotResult> ConnectAsync(TenantId tenantId, string botToken, string webhookBaseUrl, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<DisconnectTelegramBotResult> DisconnectAsync(TenantId tenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
