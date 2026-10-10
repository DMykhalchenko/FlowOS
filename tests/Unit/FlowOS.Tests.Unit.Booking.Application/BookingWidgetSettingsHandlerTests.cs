// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Booking.Application;

internal sealed class FakeWidgetSettingsRepository : IBookingWidgetSettingsRepository
{
    private readonly List<BookingWidgetSettings> _store = [];
    public int Count => _store.Count;
    public int Saves { get; private set; }

    public Task<BookingWidgetSettings?> FindByTenantAsync(TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(s => s.TenantId == tenantId));
    public Task<BookingWidgetSettings> GetOrCreateAsync(TenantId tenantId, DateTimeOffset now, CancellationToken ct)
    {
        var settings = _store.FirstOrDefault(s => s.TenantId == tenantId);
        if (settings is null)
        {
            settings = BookingWidgetSettings.Create(tenantId, now);
            _store.Add(settings);
        }

        return Task.FromResult(settings);
    }
    public Task SaveChangesAsync(CancellationToken ct) { Saves++; return Task.CompletedTask; }
}

internal sealed class WidgetFakeProEntitlement(params TenantId[] proTenants) : IProEntitlementQuery
{
    public Task<bool> IsProAsync(TenantId tenant, CancellationToken ct) => Task.FromResult(proTenants.Contains(tenant));
    public Task<bool> IsProAsync(PlatformActorId actor, CancellationToken ct) => Task.FromResult(false);
    public Task<bool> IsAtLeastAsync(TenantId tenant, ProTier minimumTier, CancellationToken ct) => Task.FromResult(false);
    public Task<bool> IsAtLeastAsync(PlatformActorId actor, ProTier minimumTier, CancellationToken ct) => Task.FromResult(false);
}

// #7249 — the «Віджет запису» settings: defaults for a studio that never opened the section, one
// row per studio, Pro required to change anything except taking a site away, and no leak between tenants.
public sealed class BookingWidgetSettingsHandlerTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly TenantId OtherStudio = TenantId.New();

    private static (UpdateBookingWidgetSettingsHandler Update, GetBookingWidgetSettingsQueryHandler Get, FakeWidgetSettingsRepository Repo)
        Build(params TenantId[] proTenants)
    {
        var repo = new FakeWidgetSettingsRepository();
        return (new UpdateBookingWidgetSettingsHandler(repo, new WidgetFakeProEntitlement(proTenants)),
            new GetBookingWidgetSettingsQueryHandler(repo), repo);
    }

    [Fact]
    public async Task Get_NoRow_ReadsAsNoSiteDefaultColourDisciplineFirst()
    {
        var (_, get, _) = Build(Studio);

        var dto = await get.HandleAsync(new GetBookingWidgetSettingsQuery(Studio), CancellationToken.None);

        Assert.Empty(dto.Origins);
        Assert.Equal(WidgetColour.Default.Hex, dto.ColourHex);
        Assert.Equal(WidgetColour.LightInk, dto.InkHex);
        Assert.Equal(WidgetFirstStep.Discipline, dto.FirstStep);
    }

    [Fact]
    public async Task EveryWrite_UpdatesTheOneRowInPlace()
    {
        var (update, get, repo) = Build(Studio);

        await update.HandleAsync(new AddBookingWidgetOriginCommand(Studio, "https://studio.example/schedule"), CancellationToken.None);
        await update.HandleAsync(new SetBookingWidgetColourCommand(Studio, "#C08A7A"), CancellationToken.None);
        var returned = await update.HandleAsync(new SetBookingWidgetFirstStepCommand(Studio, WidgetFirstStep.Teacher), CancellationToken.None);

        var read = await get.HandleAsync(new GetBookingWidgetSettingsQuery(Studio), CancellationToken.None);
        Assert.Equal(1, repo.Count);
        Assert.Equal(3, repo.Saves);
        Assert.Equal(["https://studio.example"], read.Origins);
        Assert.Equal("#c08a7a", read.ColourHex);
        Assert.Equal(WidgetColour.DarkInk, read.InkHex);
        Assert.Equal(WidgetFirstStep.Teacher, read.FirstStep);
        Assert.Equal(read.Origins, returned.Origins);
    }

    [Fact]
    public async Task Add_AnInvalidOrigin_IsRefusedAndNothingIsSaved()
    {
        var (update, _, repo) = Build(Studio);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => update.HandleAsync(
            new AddBookingWidgetOriginCommand(Studio, "https://studio.example; frame-ancestors *"), CancellationToken.None));

        Assert.Equal(WidgetOrigin.InvalidError, error.Message);
        Assert.Equal(0, repo.Count);
        Assert.Equal(0, repo.Saves);
    }

    [Fact]
    public async Task SetColour_BelowAa_IsRefusedAndThePreviousColourStays()
    {
        var (update, get, _) = Build(Studio);
        await update.HandleAsync(new SetBookingWidgetColourCommand(Studio, "#3a5466"), CancellationToken.None);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => update.HandleAsync(
            new SetBookingWidgetColourCommand(Studio, "#5e7a3f"), CancellationToken.None));

        Assert.Equal(WidgetColour.LowContrastError, error.Message);
        Assert.Equal("#3a5466", (await get.HandleAsync(new GetBookingWidgetSettingsQuery(Studio), CancellationToken.None)).ColourHex);
    }

    [Fact]
    public async Task Writes_WithoutPro_AreRefused()
    {
        var (update, _, repo) = Build();

        var add = await Assert.ThrowsAsync<InvalidOperationException>(() => update.HandleAsync(
            new AddBookingWidgetOriginCommand(Studio, "https://studio.example"), CancellationToken.None));
        var colour = await Assert.ThrowsAsync<InvalidOperationException>(() => update.HandleAsync(
            new SetBookingWidgetColourCommand(Studio, "#3a5466"), CancellationToken.None));
        var step = await Assert.ThrowsAsync<InvalidOperationException>(() => update.HandleAsync(
            new SetBookingWidgetFirstStepCommand(Studio, WidgetFirstStep.Teacher), CancellationToken.None));

        Assert.All([add, colour, step], e => Assert.Equal(DomainErrorCodes.Platform.ProRequired, e.Message));
        Assert.Equal(0, repo.Saves);
    }

    // A studio whose plan lapsed must still be able to take a site off the list: that write switches
    // the widget off there, and refusing it would keep a site allowed against its owner's wish.
    [Fact]
    public async Task RemoveOrigin_WithoutPro_StillWorks()
    {
        var repo = new FakeWidgetSettingsRepository();
        var asPro = new UpdateBookingWidgetSettingsHandler(repo, new WidgetFakeProEntitlement(Studio));
        await asPro.HandleAsync(new AddBookingWidgetOriginCommand(Studio, "https://studio.example"), CancellationToken.None);
        var lapsed = new UpdateBookingWidgetSettingsHandler(repo, new WidgetFakeProEntitlement());

        var dto = await lapsed.HandleAsync(
            new RemoveBookingWidgetOriginCommand(Studio, "https://studio.example"), CancellationToken.None);

        Assert.Empty(dto.Origins);
    }

    [Fact]
    public async Task OneStudiosSettings_AreNotReadOrChangedByAnother()
    {
        var (update, get, repo) = Build(Studio, OtherStudio);
        await update.HandleAsync(new AddBookingWidgetOriginCommand(Studio, "https://studio.example"), CancellationToken.None);

        await update.HandleAsync(new AddBookingWidgetOriginCommand(OtherStudio, "https://other.example"), CancellationToken.None);
        await update.HandleAsync(new RemoveBookingWidgetOriginCommand(OtherStudio, "https://studio.example"), CancellationToken.None);

        Assert.Equal(2, repo.Count);
        Assert.Equal(["https://studio.example"],
            (await get.HandleAsync(new GetBookingWidgetSettingsQuery(Studio), CancellationToken.None)).Origins);
        Assert.Equal(["https://other.example"],
            (await get.HandleAsync(new GetBookingWidgetSettingsQuery(OtherStudio), CancellationToken.None)).Origins);
    }
}
