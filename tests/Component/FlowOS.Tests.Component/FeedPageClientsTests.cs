using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.CRM;
using FlowOS.Web.Feed;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2973 — «Клієнти»: a row opens ClientDetail in the feed's master-detail pane, and closing it must give
// the drum back. It did not: ClearSelection nulled every selection field except _selectedClient, and
// DetailOpen is a disjunction over all of them — so one opened client card pinned the pane open for the
// rest of the circuit, taking every later sheet down with it. The close test below is the regression.
public sealed class FeedPageClientsTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();
    private readonly BunitJSModuleInterop _feedFocus;

    public FeedPageClientsTests()
    {
        _feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        _feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(
        ClientDto client, bool deepLinked = false)
    {
        Services.AddScoped<IActiveFeedStore>(_ => new ClientsOnlyFeedStore([Item(client)]));
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.AddScoped<ICrmAdminClient>(_ => new FakeCrmAdminClient(client));

        // Registrations must all be in place before the first service is resolved, so the deep link is
        // navigated here rather than by the test body.
        if (deepLinked)
            Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?client={client.Id}");

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()),
        ], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());
    }

    [Fact]
    public void TappingRow_OpensClientDetail()
    {
        var cut = RenderFeed(Client("Дарія", "Коваль"));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd .fd-item")));
        cut.Find(".fc-open").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<ClientDetail>()));
    }

    // #3373 — RelationshipStartedAt is always in the past, so every row's EndUtc is always in the past too:
    // without Stream="true" every single client row would carry the «Відбулося» past-mark, distinguishing
    // nothing. The drum itself stays (unlike the student living stream, #3334) — only the mark is suppressed.
    [Fact]
    public void ClientRow_NeverCarriesThePastMark_ButKeepsTheDrum()
    {
        var cut = RenderFeed(Client("Дарія", "Коваль"));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd .fd-item")));
        Assert.Empty(cut.FindAll(".fc-card--past"));
        Assert.Empty(cut.FindAll(".fc-past-label"));
        Assert.Empty(cut.FindAll(".fd--stream"));
    }

    // The bug itself: «Назад» left the sheet on screen forever, because the client selection survived it.
    [Fact]
    public async Task ClosingClientDetail_ClosesTheDetailPane()
    {
        var cut = RenderFeed(Client("Дарія", "Коваль"));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fc-open")));
        cut.Find(".fc-open").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<ClientDetail>()));

        var dock = Services.GetRequiredService<ShellDockState>();
        await cut.InvokeAsync(() => dock.Current!.Keys!.Single(k => k.IconName == "back-arrow").OnClick.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindComponents<ClientDetail>());
            // The pane itself, not only its body: DetailOpen is what the stuck field held true, and
            // `fmd-detail-open` is the class that expression renders.
            Assert.Empty(cut.FindAll(".fmd-detail-open"));
        });
    }

    // The other half of #2973: /admin/crm/{id} redirects here with ?client={id}, and the link is documented
    // as «honoured once». It was not — the guard asked whether a client was open, which is true again the
    // instant the card is closed, so the next feed reload re-opened it and the deep link became a sheet
    // that would not stay shut.
    [Fact]
    public async Task DeepLinkedClient_OpensOnce_AndDoesNotReopenAfterClosing()
    {
        var client = Client("Дарія", "Коваль");
        var cut = RenderFeed(client, deepLinked: true);

        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<ClientDetail>()));

        var dock = Services.GetRequiredService<ShellDockState>();
        await cut.InvokeAsync(() => dock.Current!.Keys!.Single(k => k.IconName == "back-arrow").OnClick.InvokeAsync());
        cut.WaitForAssertion(() => Assert.Empty(cut.FindComponents<ClientDetail>()));

        // A reload is what re-opened it: the query parameter is still in the URL. Switching the cell away
        // and back is the cheapest real gesture that reloads — the same reload an edit or a note performs.
        var bar = cut.FindComponent<FlowFeedGroupBar>();
        await cut.InvokeAsync(() => bar.Instance.OnActivate.InvokeAsync(FeedGroupPolicy.SlotsId));
        await cut.InvokeAsync(() => bar.Instance.OnActivate.InvokeAsync(FeedGroupPolicy.ClientsId));

        cut.WaitForAssertion(() => Assert.Empty(cut.FindComponents<ClientDetail>()));
    }

    // #5239 — `OnMessageClick` was declared on `CrmClientDetail` since #1631 but never forwarded past
    // `ClientDetail`, so the FlowPlate «Написати» button rendered nothing for any client (HasDelegate
    // permanently false). This is the regression: the button must now exist and open SendNotificationSheet
    // with THIS client locked in, the same hand-off «Оплата» already gets via RecordPaymentSheet (#4797).
    [Fact]
    public void TappingWriteAction_OpensSendNotificationSheet_WithClientPreset()
    {
        var client = Client("Дарія", "Коваль");
        var cut = RenderFeed(client);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fc-open")));
        cut.Find(".fc-open").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<ClientDetail>()));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cc-ak-prim")));
        cut.Find(".cc-ak-prim").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<SendNotificationSheet>()));
        var sheet = cut.FindComponent<SendNotificationSheet>();
        Assert.Equal(client, sheet.Instance.PresetClient);
        Assert.Contains($"{client.FirstName} {client.LastName}", cut.Markup, StringComparison.Ordinal);
        // The locked recipient replaces the picker entirely — never both on screen at once.
        Assert.Empty(cut.FindComponents<FlowClientPicker>());
    }

    private static ClientFeedItem Item(ClientDto client) =>
        new(client, $"{client.FirstName} {client.LastName}", "Активний");

    private static ClientDto Client(string firstName, string lastName) => new(
        Guid.NewGuid(), firstName, lastName, $"{firstName}@example.com", null, "Active",
        GdprConsentGiven: true, IsErased: false, RelationshipStartedAt: DateTimeOffset.UtcNow.AddDays(-3));

    private sealed class ClientsOnlyFeedStore(IReadOnlyList<ClientFeedItem> items) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. items]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
            new FeedGroup(FeedGroupPolicy.ClientsId, "Feed.GroupClients", AllowsCreate: true, FeedRole.Clients,
                (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. items])),
            // A second cell exists only so a test can switch away and back — the reload that used to
            // resurrect the deep-linked card (#2973).
            new FeedGroup(FeedGroupPolicy.SlotsId, "Feed.GroupSlots", AllowsCreate: false, FeedRole.Slots,
                (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([])),
        ]);
    }

    private sealed class FakeCrmAdminClient(ClientDto client) : ICrmAdminClient
    {
        public Task<PagedResult<ClientDto>> SearchClientsAsync(TenantId tenantId, string? searchTerm, int page, int pageSize, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<ClientDto>> GetJoinedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ClientDto>>([client]);

        public Task<ClientDto?> GetClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => Task.FromResult<ClientDto?>(client);

        public Task<ClientCardModel?> GetClientCardAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => Task.FromResult<ClientCardModel?>(new ClientCardModel(
                client.Id, client.FirstName, client.LastName, client.Email, client.Phone, client.Status,
                IsErased: false, IsLinked: false,
                IsEmailConfirmed: false, IsPhoneVerified: null, IsTelegramConnected: false,
                PrivateNote: null,
                TotalBookings: 0, ConfirmedBookings: 0, LastSeenAt: null,
                UsableMemberships: [], RecentActivity: []));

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

    private sealed class NullFeedAssistProvider : IFeedAssistProvider
    {
        public FeedAssistSet? GetAssist(FeedRole role, string feedGroupId, FeedAssistContext context, FeedEmptyReason reason = FeedEmptyReason.Unknown) => null;
    }

    private sealed class NullStudentClient : IStudentClient
    {
        public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<StudentProfileDto?>(null);

        public Task<StudentProfileDto> SetDisciplinePreferencesAsync(
            PlatformActorId actorId, string displayName, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<StudentProfileDto> SetLocationAsync(
            PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(
            PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudentFeedItemDto>>([]);
    }
}
