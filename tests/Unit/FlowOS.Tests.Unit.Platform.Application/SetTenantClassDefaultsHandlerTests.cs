// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #6957 / DEC-165 — the studio's default class format and room link, gated on the STUDIO's own Pro (never
// the caller's): only a change INTO an Online format or a link needs it.
public sealed class SetTenantClassDefaultsHandlerTests
{
    private const string Room = "https://meet.example.com/studio-room";

    private sealed class FakePro(TenantId proTenant) : IProEntitlementQuery
    {
        public Task<bool> IsProAsync(TenantId tenant, CancellationToken cancellationToken) => Task.FromResult(tenant == proTenant);

        public Task<bool> IsProAsync(PlatformActorId actor, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<bool> IsAtLeastAsync(TenantId tenant, ProTier minimumTier, CancellationToken cancellationToken) => Task.FromResult(tenant == proTenant);

        public Task<bool> IsAtLeastAsync(PlatformActorId actor, ProTier minimumTier, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private static (FakeTenantRepository Repo, Tenant Tenant) NewStudio()
    {
        var tenant = Tenant.Create(TenantId.New(), "Studio A", "studio-a");
        var repo = new FakeTenantRepository();
        repo.Add(tenant);
        return (repo, tenant);
    }

    private static Task SetAsync(FakeTenantRepository repo, Tenant tenant, bool isPro, ClassFormat? format, string? link) =>
        new SetTenantClassDefaultsHandler(repo, new FakePro(isPro ? tenant.Id : TenantId.New()))
            .HandleAsync(new SetTenantClassDefaultsCommand(tenant.Id, format, link), CancellationToken.None);

    [Fact]
    public async Task Pro_SetsBothValues()
    {
        var (repo, tenant) = NewStudio();

        await SetAsync(repo, tenant, isPro: true, ClassFormat.Online, Room);

        Assert.Equal(ClassFormat.Online, tenant.DefaultClassFormat);
        Assert.Equal(Room, tenant.DefaultMeetingLink);
    }

    [Fact]
    public async Task NotPro_OnlineFormat_IsRefused_AndNothingChanges()
    {
        var (repo, tenant) = NewStudio();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => SetAsync(repo, tenant, isPro: false, ClassFormat.Online, null));

        Assert.Equal("platform.pro_required", ex.Message);
        Assert.Null(tenant.DefaultClassFormat);
    }

    [Fact]
    public async Task NotPro_Link_IsRefused()
    {
        var (repo, tenant) = NewStudio();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => SetAsync(repo, tenant, isPro: false, null, Room));

        Assert.Equal("platform.pro_required", ex.Message);
        Assert.Null(tenant.DefaultMeetingLink);
    }

    [Fact]
    public async Task NotPro_InPersonFormat_IsAllowed()
    {
        var (repo, tenant) = NewStudio();

        await SetAsync(repo, tenant, isPro: false, ClassFormat.InPerson, null);

        Assert.Equal(ClassFormat.InPerson, tenant.DefaultClassFormat);
    }

    [Fact]
    public async Task LapsedPro_CanClearTheDefaults()
    {
        var (repo, tenant) = NewStudio();
        await SetAsync(repo, tenant, isPro: true, ClassFormat.Online, Room);

        await SetAsync(repo, tenant, isPro: false, null, null);

        Assert.Null(tenant.DefaultClassFormat);
        Assert.Null(tenant.DefaultMeetingLink);
    }

    [Fact]
    public async Task AnotherStudiosPro_DoesNotOpenTheGate()
    {
        var (repo, tenant) = NewStudio();
        var otherStudio = TenantId.New();
        var handler = new SetTenantClassDefaultsHandler(repo, new FakePro(otherStudio));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new SetTenantClassDefaultsCommand(tenant.Id, ClassFormat.Online, Room), CancellationToken.None));

        Assert.Equal("platform.pro_required", ex.Message);
    }

    [Fact]
    public async Task UnknownTenant_IsRefused()
    {
        var handler = new SetTenantClassDefaultsHandler(new FakeTenantRepository(), new FakePro(TenantId.New()));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new SetTenantClassDefaultsCommand(TenantId.New(), null, null), CancellationToken.None));

        Assert.Equal("tenant.not_found", ex.Message);
    }
}
