// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Web.Components.Pages.Admin.Payments;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.CRM;
using FlowOS.Web.Payments;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Radzen;
using Xunit;

namespace FlowOS.Tests.Component;

// #4758 — removing the AmountHelp/Description fields left `_description` in place, still gating
// `CanSubmit` while nothing could ever set it: the form could no longer be submitted at all. These
// tests are the regression guard the bug's "Regression Test Needed: yes" asks for — they render the
// page with every remaining field filled and assert the panel actually becomes submittable, and that
// submitting sends a description LiqPay's hosted page still needs, built from the order id instead of
// typed by the admin.
// #4781 — Callback URL / Return URL were mandatory raw inputs a host had no way to know a valid
// value for. The page now computes both itself from NavigationManager.BaseUri, matching
// BookingPage.razor/MembershipPurchasePage.razor.
public sealed class CheckoutPageTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();
    private readonly FakeCrmAdminClient _crmClient = new();
    private readonly FakePaymentAdminClient _paymentClient = new();

    public CheckoutPageTests()
    {
        // FlowClientPicker → FlowEntityPicker → FlowDataGrid renders through Radzen.
        Services.AddRadzenComponents();
        Services.AddSingleton<ICrmAdminClient>(_crmClient);
        Services.AddSingleton<IPaymentAdminClient>(_paymentClient);
    }

    [Fact]
    public async Task AllFieldsFilled_NoDescriptionInput_BecomesSubmittable_AndSendsAnOrderBasedDescription()
    {
        var client = SeedClient(Guid.NewGuid(), "Олена", "Коваль");
        _crmClient.Seed(client);

        var cut = RenderPage();
        var panel = cut.FindComponent<FlowCreatePanel>();

        // No description, callback URL, or return URL input exists on the page at all (#4758, #4781)
        // — only order id, amount, and the client picker.
        Assert.Empty(cut.FindAll("[name=checkout-description]"));
        Assert.Empty(cut.FindAll("[name=checkout-callback]"));
        Assert.Empty(cut.FindAll("[name=checkout-return]"));

        cut.Find("input[name=checkout-order-id]").Change("ORDER-1");
        cut.Find("input[name=checkout-amount]").Change("10000");
        await cut.InvokeAsync(() => cut.FindComponent<FlowClientPicker>().Instance.SelectedChanged.InvokeAsync(client));

        // The bug: with `_description` still gating CanSubmit and no way left to set it, this stayed
        // false forever. It must become true once every remaining, actually-rendered field is filled.
        cut.WaitForAssertion(() => Assert.True(panel.Instance.CanSave));

        await cut.InvokeAsync(() => panel.Instance.OnSave!());

        Assert.Equal("ORDER-1", _paymentClient.LastOrderId);
        Assert.False(string.IsNullOrWhiteSpace(_paymentClient.LastDescription));
        Assert.Contains("ORDER-1", _paymentClient.LastDescription);

        // #4781 — the page must compute these itself; a host is never asked to type them.
        Assert.False(string.IsNullOrWhiteSpace(_paymentClient.LastCallbackUrl));
        Assert.Contains("/payments/callback", _paymentClient.LastCallbackUrl);
        Assert.False(string.IsNullOrWhiteSpace(_paymentClient.LastReturnUrl));
        Assert.EndsWith("/admin/payments", _paymentClient.LastReturnUrl);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/admin/payments/checkout");

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("tenant_id", TenantGuid.ToString()),
        ], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<CheckoutPage>());
    }

    private static ClientDto SeedClient(Guid id, string firstName, string lastName) =>
        new(id, firstName, lastName, $"{firstName.ToLowerInvariant()}@example.com", null, "Active",
            GdprConsentGiven: true, IsErased: false);

    private sealed class FakeCrmAdminClient : ICrmAdminClient
    {
        private readonly Dictionary<Guid, ClientDto> _clients = [];

        public void Seed(ClientDto client) => _clients[client.Id] = client;

        public Task<PagedResult<ClientDto>> SearchClientsAsync(
            TenantId tenantId, string? searchTerm, int page, int pageSize, CancellationToken cancellationToken)
            => Task.FromResult(new PagedResult<ClientDto>([.. _clients.Values], _clients.Count, page, pageSize));

        public Task<ClientDto?> GetClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
        {
            _clients.TryGetValue(clientId, out var client);
            return Task.FromResult(client);
        }

        public Task<IReadOnlyList<ClientDto>> GetJoinedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ClientDto>>([]);
        public Task<ClientCardModel?> GetClientCardAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto> CreateClientAsync(TenantId tenantId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto> UpdateClientAsync(TenantId tenantId, Guid clientId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto> InactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto> SetClientNoteAsync(TenantId tenantId, Guid clientId, string? note, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<string> InviteClientAsStudentAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto?> GetClientByActorAsync(TenantId tenantId, Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<ClientDto?>(null);
        public Task<IReadOnlyList<(TenantId TenantId, Guid ClientId, string TenantName)>> GetStudiosWhereActorIsClientAsync(Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<(TenantId, Guid, string)>>([]);
    }

    private sealed class FakePaymentAdminClient : IPaymentAdminClient
    {
        public string? LastOrderId { get; private set; }
        public string? LastDescription { get; private set; }
        public string? LastCallbackUrl { get; private set; }
        public string? LastReturnUrl { get; private set; }

        public Task<PagedResult<PaymentDto>> GetPaymentsAsync(TenantId tenantId, PaymentStatus? status, int page, int pageSize, CancellationToken cancellationToken)
            => Task.FromResult(new PagedResult<PaymentDto>([], 0, page, pageSize));

        public Task<LiqPayCheckoutResult> GenerateCheckoutAsync(
            TenantId tenantId, Guid clientId, string orderId, long amountKopecks, string description,
            string callbackUrl, string returnUrl, CancellationToken cancellationToken)
        {
            LastOrderId = orderId;
            LastDescription = description;
            LastCallbackUrl = callbackUrl;
            LastReturnUrl = returnUrl;
            return Task.FromResult(new LiqPayCheckoutResult("data", "signature", Guid.NewGuid()));
        }
    }
}
