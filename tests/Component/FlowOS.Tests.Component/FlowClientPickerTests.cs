using Bunit;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.CRM;
using Microsoft.Extensions.DependencyInjection;
using Radzen;
using Xunit;

namespace FlowOS.Tests.Component;

// #6245 — FlowClientPicker's no-match state (true-empty and no-results collapse to the same
// FlowEntityPicker branch) offers an inline create-new-person affordance over #6123's widened,
// phone-and-email-optional Client.Create(), feeding the new client through the same
// OnClientSelectedAsync pick path a search-result row already uses.
public sealed class FlowClientPickerTests : FlowOSTestContext
{
    private readonly FakeCrmAdminClient _crmClient = new();
    private readonly TenantId _tenantId = new(Guid.NewGuid());

    public FlowClientPickerTests()
    {
        Services.AddRadzenComponents();
        Services.AddSingleton<ICrmAdminClient>(_crmClient);
    }

    private IRenderedComponent<FlowClientPicker> RenderPicker(ClientDto? selectedChanged = null) =>
        Render<FlowClientPicker>(p => p
            .Add(x => x.TenantId, _tenantId)
            .Add(x => x.Label, "Client")
            .Add(x => x.AllowCreate, true));

    private static void Search(IRenderedComponent<FlowClientPicker> cut) =>
        cut.Find("button.flow-button-secondary").Click();

    // #6283 review (Tesseract) — AllowCreate defaults to false so the other 7 FlowClientPicker
    // callers (CreateSlotPage, CheckoutPage, PlaceOrderPage, JoinWaitlistSheet, RecordPaymentSheet,
    // SendNotificationSheet, CreateBookingPage) keep their pre-#6245 no-match state byte-identical.
    [Fact]
    public void AllowCreateDefaultFalse_NeverShowsCreateTrigger_EvenAfterNoMatchSearch()
    {
        var cut = Render<FlowClientPicker>(p => p
            .Add(x => x.TenantId, _tenantId)
            .Add(x => x.Label, "Client"));

        Search(cut);

        // The empty MESSAGE ("p.flow-muted", FlowEntityPicker.razor) still renders — proving the
        // no-match branch was actually reached, not just that the trigger's selector never matched.
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("p.flow-muted")));
        Assert.Empty(cut.FindAll(".fcp-create-trigger"));
    }

    [Fact]
    public void NoMatch_ShowsCreateTrigger_NotBeforeSearchRuns()
    {
        var cut = RenderPicker();

        // Nobody has searched yet — the picker has not queried, so no empty state (and no trigger)
        // has anything to attach to.
        Assert.Empty(cut.FindAll(".fcp-create-trigger"));

        Search(cut);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fcp-create-trigger")));
    }

    [Fact]
    public void CreateTrigger_Click_RevealsInlineForm()
    {
        var cut = RenderPicker();
        Search(cut);
        cut.WaitForAssertion(() => cut.Find(".fcp-create-trigger").Click());

        Assert.NotEmpty(cut.FindAll("input[name=client-picker-create-first-name]"));
        Assert.NotEmpty(cut.FindAll("input[name=client-picker-create-last-name]"));
        Assert.NotEmpty(cut.FindAll("input[name=client-picker-create-email]"));
        Assert.NotEmpty(cut.FindAll("input[name=client-picker-create-phone]"));
        // The trigger itself is gone while the form is open — one action at a time.
        Assert.Empty(cut.FindAll(".fcp-create-trigger"));
    }

    [Fact]
    public async Task SubmittingNameOnly_CreatesClient_WithNullEmailAndPhone_AndSelectsIt()
    {
        ClientDto? selected = null;
        var cut = Render<FlowClientPicker>(p => p
            .Add(x => x.TenantId, _tenantId)
            .Add(x => x.Label, "Client")
            .Add(x => x.AllowCreate, true)
            .Add(x => x.SelectedChanged, (ClientDto? c) => selected = c));

        Search(cut);
        cut.WaitForAssertion(() => cut.Find(".fcp-create-trigger").Click());

        cut.Find("input[name=client-picker-create-first-name]").Change("Taras");
        cut.Find("input[name=client-picker-create-last-name]").Change("Bulba");

        await cut.InvokeAsync(() => cut.Find("form").Submit());

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(1, _crmClient.CreateCount);
            Assert.Equal("Taras", _crmClient.LastFirstName);
            Assert.Equal("Bulba", _crmClient.LastLastName);
            Assert.Null(_crmClient.LastEmail);
            Assert.Null(_crmClient.LastPhone);

            // Same pick path a search-result row uses — no separate confirm/selection mechanism.
            Assert.NotNull(selected);
            Assert.Equal("Taras", selected!.FirstName);
        });
    }

    [Fact]
    public async Task SubmittingWithEmailAndPhone_PassesThemThrough()
    {
        var cut = RenderPicker();
        Search(cut);
        cut.WaitForAssertion(() => cut.Find(".fcp-create-trigger").Click());

        cut.Find("input[name=client-picker-create-first-name]").Change("Lesia");
        cut.Find("input[name=client-picker-create-last-name]").Change("Ukrainka");
        cut.Find("input[name=client-picker-create-email]").Change("lesia@example.com");
        cut.Find("input[name=client-picker-create-phone]").Change("+380501234567");

        await cut.InvokeAsync(() => cut.Find("form").Submit());

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(1, _crmClient.CreateCount);
            Assert.Equal("lesia@example.com", _crmClient.LastEmail);
            Assert.Equal("+380501234567", _crmClient.LastPhone);
        });
    }

    [Fact]
    public async Task MissingRequiredName_FailsValidation_DoesNotCreate()
    {
        var cut = RenderPicker();
        Search(cut);
        cut.WaitForAssertion(() => cut.Find(".fcp-create-trigger").Click());

        // Leave first/last name blank — only #6123's name-only floor (first+last required) is
        // enforced client-side; email/phone stay optional.
        await cut.InvokeAsync(() => cut.Find("form").Submit());

        Assert.Equal(0, _crmClient.CreateCount);
    }

    // #6453 — the checkout page's attendee-first ordering, extended down to the component this behaviour
    // actually lives in: PriorityClients (default null) is what CheckoutPage feeds the occurrence's roster
    // through.
    [Fact]
    public void PriorityClients_ListedFirst_InTheDefaultUntypedSearch()
    {
        var priority = new ClientDto(Guid.NewGuid(), "Ранкова", "Йога", "ranok@example.com", null, "Active", GdprConsentGiven: true, IsErased: false);
        var other = new ClientDto(Guid.NewGuid(), "Тарас", "Бульба", "taras@example.com", null, "Active", GdprConsentGiven: true, IsErased: false);
        _crmClient.Seed(priority);
        _crmClient.Seed(other);

        var cut = Render<FlowClientPicker>(p => p
            .Add(x => x.TenantId, _tenantId)
            .Add(x => x.Label, "Client")
            .Add(x => x.PriorityClients, (IReadOnlyList<ClientDto>)[priority]));

        Search(cut);

        cut.WaitForAssertion(() =>
        {
            var names = cut.FindAll(".fep-result-name").Select(n => n.TextContent).ToList();
            Assert.Equal(2, names.Count);
            Assert.Equal("Ранкова Йога", names[0]);
            Assert.Equal("Тарас Бульба", names[1]);
        });
    }

    // The moment the operator types and searches a name, PriorityClients stops steering the result: a
    // client not on the roster must still be findable by the ordinary tenant-wide search.
    [Fact]
    public void ATypedSearch_StillFindsAClientNotInPriorityClients()
    {
        var priority = new ClientDto(Guid.NewGuid(), "Ранкова", "Йога", "ranok@example.com", null, "Active", GdprConsentGiven: true, IsErased: false);
        var other = new ClientDto(Guid.NewGuid(), "Тарас", "Бульба", "taras@example.com", null, "Active", GdprConsentGiven: true, IsErased: false);
        _crmClient.Seed(priority);
        _crmClient.Seed(other);

        var cut = Render<FlowClientPicker>(p => p
            .Add(x => x.TenantId, _tenantId)
            .Add(x => x.Label, "Client")
            .Add(x => x.PriorityClients, (IReadOnlyList<ClientDto>)[priority]));

        cut.Find("input[name=client-picker-search]").Change("Бульба");
        Search(cut);

        cut.WaitForAssertion(() =>
        {
            var names = cut.FindAll(".fep-result-name").Select(n => n.TextContent).ToList();
            Assert.Single(names);
            Assert.Equal("Тарас Бульба", names[0]);
        });
    }

    private sealed class FakeCrmAdminClient : ICrmAdminClient
    {
        // #6453 — seedable, so PriorityClients tests can prove the general search still finds a client
        // not in the supplied priority list. Every other test in this file seeds nothing, so
        // SearchClientsAsync still returns empty for them — byte-identical to the fixed [] before this.
        private readonly Dictionary<Guid, ClientDto> _clients = [];
        public void Seed(ClientDto client) => _clients[client.Id] = client;

        public int CreateCount { get; private set; }
        public string? LastFirstName { get; private set; }
        public string? LastLastName { get; private set; }
        public string? LastEmail { get; private set; }
        public string? LastPhone { get; private set; }

        public Task<ClientDto> CreateClientAsync(TenantId tenantId, string firstName, string lastName, string? email, string? phone, CancellationToken cancellationToken)
        {
            CreateCount++;
            LastFirstName = firstName;
            LastLastName = lastName;
            LastEmail = email;
            LastPhone = phone;
            return Task.FromResult(new ClientDto(
                Guid.NewGuid(), firstName, lastName, email, phone, "Active",
                GdprConsentGiven: true, IsErased: false));
        }

        public Task<ClientDto> CreateAnonymousVisitorAsync(TenantId tenantId, string? displayLabel, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PagedResult<ClientDto>> SearchClientsAsync(TenantId tenantId, string? searchTerm, int page, int pageSize, CancellationToken cancellationToken)
        {
            var items = string.IsNullOrWhiteSpace(searchTerm)
                ? [.. _clients.Values]
                : _clients.Values.Where(c => $"{c.FirstName} {c.LastName}".Contains(searchTerm, StringComparison.OrdinalIgnoreCase)).ToList();
            return Task.FromResult(new PagedResult<ClientDto>(items, items.Count, page, pageSize));
        }

        public Task<IReadOnlyList<ClientDto>> GetJoinedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ClientDto>>([]);

        public Task<ClientDto?> GetClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ClientCardModel?> GetClientCardAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ClientDto> UpdateClientAsync(TenantId tenantId, Guid clientId, string firstName, string lastName, string? email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ClientDto> InactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto> ReactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<MergeCandidates> GetMergeCandidatesAsync(TenantId tenantId, Guid startedFrom, string? searchTerm, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ClientDto> MergeClientsAsync(TenantId tenantId, Guid survivorId, Guid retiredId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ClientDto> SetClientNoteAsync(TenantId tenantId, Guid clientId, string? note, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<string> InviteClientAsStudentAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ClientDto?> GetClientByActorAsync(TenantId tenantId, Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<ClientDto?>(null);

        public Task<IReadOnlyList<(TenantId TenantId, Guid ClientId, string TenantName)>> GetStudiosWhereActorIsClientAsync(Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<(TenantId, Guid, string)>>([]);
    }
}
