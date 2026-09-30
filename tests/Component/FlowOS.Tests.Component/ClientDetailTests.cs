// SPDX-License-Identifier: Apache-2.0
using System.Linq;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.CRM;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #6186 — CanSaveEdit unconditionally required a non-blank email, so a phone-only client (or one with
// no display name yet — Client.CreateLinked's fallback-name case) could never be renamed: the Save
// (Zberegty) dock key stayed disabled no matter what the host typed. Client.UpdateProfile's own guard
// (INV-CRM-003, DEC-133/#5894) only requires EITHER an email OR a phone — this pins the dock key to
// that same rule rather than a stricter one invented on the screen.
public sealed class ClientDetailTests : FlowOSTestContext
{
    private readonly FakeCrmAdminClient _crmClient = new();

    public ClientDetailTests()
    {
        Services.AddScoped<ICrmAdminClient>(_ => _crmClient);
    }

    [Fact]
    public void SaveKey_IsEnabled_ForAPhoneOnlyClientWithNoEmail()
    {
        var clientId = Guid.NewGuid();
        _crmClient.Card = MakeCard(clientId, email: null, phone: "+380501234567");

        var cut = Render<ClientDetail>(p => p
            .Add(c => c.ClientId, clientId)
            .Add(c => c.TenantId, Guid.NewGuid()));

        EnterEditMode(cut);

        var saveKey = Services.GetRequiredService<ShellDockState>().Current!.Keys!
            .Single(k => k.IconName == "save");
        Assert.True(saveKey.Enabled);
    }

    [Fact]
    public void SaveKey_IsDisabled_WhenNeitherEmailNorPhoneIsSet()
    {
        var clientId = Guid.NewGuid();
        _crmClient.Card = MakeCard(clientId, email: null, phone: null);

        var cut = Render<ClientDetail>(p => p
            .Add(c => c.ClientId, clientId)
            .Add(c => c.TenantId, Guid.NewGuid()));

        EnterEditMode(cut);

        var saveKey = Services.GetRequiredService<ShellDockState>().Current!.Keys!
            .Single(k => k.IconName == "save");
        Assert.False(saveKey.Enabled);
    }

    [Theory]
    [InlineData("Inactive", true, false)]
    [InlineData("Active", false, true)]
    [InlineData("Blocked", false, false)]
    public void DockOffersReactivateOnlyForAnInactiveClient(string status, bool reactivate, bool inactivate)
    {
        var clientId = Guid.NewGuid();
        _crmClient.Card = MakeCard(clientId, email: "a@example.com", phone: null, status: status);

        Render<ClientDetail>(p => p
            .Add(c => c.ClientId, clientId)
            .Add(c => c.TenantId, Guid.NewGuid()));

        var keys = Services.GetRequiredService<ShellDockState>().Current!.Keys!;
        Assert.Equal(reactivate, keys.Any(k => k.IconName == "refresh"));
        Assert.Equal(inactivate, keys.Any(k => k.IconName == "cancel"));
    }

    [Fact]
    public void ReactivateKey_RestoresTheClient_AndSwapsBackToDeactivate()
    {
        var clientId = Guid.NewGuid();
        _crmClient.Card = MakeCard(clientId, email: "a@example.com", phone: null, status: "Inactive");

        var cut = Render<ClientDetail>(p => p
            .Add(c => c.ClientId, clientId)
            .Add(c => c.TenantId, Guid.NewGuid()));

        var dock = Services.GetRequiredService<ShellDockState>();
        var reactivateKey = dock.Current!.Keys!.Single(k => k.IconName == "refresh");
        Assert.NotEqual(FlowOS.Web.Components.DockKeyKind.Danger, reactivateKey.Kind);
        cut.InvokeAsync(() => reactivateKey.OnClick.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(1, _crmClient.ReactivateCalls);
            var keys = dock.Current!.Keys!;
            Assert.DoesNotContain(keys, k => k.IconName == "refresh");
            Assert.Contains(keys, k => k.IconName == "cancel");
        });
    }

    private static void EnterEditMode(Bunit.IRenderedComponent<ClientDetail> cut)
    {
        cut.WaitForAssertion(() => Assert.NotNull(cut.Instance));
        var dock = cut.Services.GetRequiredService<ShellDockState>();
        var editKey = dock.Current!.Keys!.Single(k => k.IconName == "edit");
        cut.InvokeAsync(() => editKey.OnClick.InvokeAsync());
    }

    private static ClientCardModel MakeCard(Guid id, string? email, string? phone, string status = "Active") => new(
        Id: id,
        FirstName: "Олена",
        LastName: "К.",
        Email: email,
        Phone: phone,
        Status: status,
        IsErased: false,
        IsLinked: false,
        IsEmailConfirmed: false,
        IsPhoneVerified: null,
        IsTelegramConnected: false,
        PrivateNote: null,
        TotalBookings: 0,
        ConfirmedBookings: 0,
        LastSeenAt: null,
        UsableMemberships: Array.Empty<MembershipDto>(),
        RecentActivity: Array.Empty<BookingDto>());

    private sealed class FakeCrmAdminClient : ICrmAdminClient
    {
        public ClientCardModel? Card { get; set; }

        public Task<ClientCardModel?> GetClientCardAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => Task.FromResult(Card);

        public Task<ClientDto> UpdateClientAsync(TenantId tenantId, Guid clientId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException("Update mutation is not exercised by this test.");

        public Task<PagedResult<ClientDto>> SearchClientsAsync(TenantId tenantId, string? searchTerm, int page, int pageSize, CancellationToken cancellationToken)
            => throw new NotSupportedException("Search is not exercised by this test.");

        public Task<IReadOnlyList<ClientDto>> GetJoinedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => throw new NotSupportedException("Not exercised by this test.");

        public Task<ClientDto?> GetClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException("Not exercised by this test.");

        public Task<ClientDto> CreateClientAsync(TenantId tenantId, string firstName, string lastName, string? email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException("Not exercised by this test.");

        public Task<ClientDto> CreateAnonymousVisitorAsync(TenantId tenantId, string? displayLabel, CancellationToken cancellationToken)
            => throw new NotSupportedException("Not exercised by this test.");

        public Task<ClientDto> InactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException("Not exercised by this test.");
        public int ReactivateCalls { get; private set; }

        public Task<ClientDto> ReactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
        {
            ReactivateCalls++;
            Card = Card! with { Status = "Active" };
            return Task.FromResult(new ClientDto(clientId, Card.FirstName, Card.LastName, Card.Email, Card.Phone, "Active", true, false));
        }

        public Task<ClientDto> SetClientNoteAsync(TenantId tenantId, Guid clientId, string? note, CancellationToken cancellationToken)
            => throw new NotSupportedException("Not exercised by this test.");

        public Task<string> InviteClientAsStudentAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException("Not exercised by this test.");

        public Task<ClientDto?> GetClientByActorAsync(TenantId tenantId, Guid actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException("Not exercised by this test.");

        public Task<IReadOnlyList<(TenantId TenantId, Guid ClientId, string TenantName)>> GetStudiosWhereActorIsClientAsync(Guid actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException("Not exercised by this test.");
    }
}
