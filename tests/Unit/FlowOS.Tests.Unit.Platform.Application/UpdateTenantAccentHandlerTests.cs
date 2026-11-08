// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #7439, DEC-259 — the server half of «a colour under AA cannot be saved».
public sealed class UpdateTenantAccentHandlerTests
{
    private readonly FakeTenantRepository _tenants = new();
    private readonly TenantId _id = TenantId.New();

    private UpdateTenantAccentHandler Handler()
    {
        _tenants.Add(Tenant.Create(_id, "Studio A", "studio-a"));
        return new UpdateTenantAccentHandler(_tenants);
    }

    [Fact]
    public async Task AReadyColour_IsSaved()
    {
        await Handler().HandleAsync(new UpdateTenantAccentCommand(_id, "#2f6f6a"), CancellationToken.None);

        Assert.Equal("#2f6f6a", (await _tenants.FindAsync(_id, CancellationToken.None))!.Accent!.Value.Hex);
    }

    [Fact]
    public async Task AColourUnderAA_IsRefusedWithTheRatio_AndNothingChanges()
    {
        var handler = Handler();
        await handler.HandleAsync(new UpdateTenantAccentCommand(_id, "#3d5a80"), CancellationToken.None);

        var error = await Assert.ThrowsAsync<TenantAccentContrastException>(
            () => handler.HandleAsync(new UpdateTenantAccentCommand(_id, "#b5652c"), CancellationToken.None));

        Assert.True(error.Ratio < TenantAccent.MinimumContrast);
        Assert.Equal("#3d5a80", (await _tenants.FindAsync(_id, CancellationToken.None))!.Accent!.Value.Hex);
    }

    [Fact]
    public async Task Blank_GoesBackToTheDefault()
    {
        var handler = Handler();
        await handler.HandleAsync(new UpdateTenantAccentCommand(_id, "#3d5a80"), CancellationToken.None);

        await handler.HandleAsync(new UpdateTenantAccentCommand(_id, null), CancellationToken.None);

        Assert.Null((await _tenants.FindAsync(_id, CancellationToken.None))!.Accent);
    }

    [Fact]
    public async Task AnUnknownTenant_IsRefused()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new UpdateTenantAccentHandler(_tenants).HandleAsync(new UpdateTenantAccentCommand(TenantId.New(), "#2f6f6a"), CancellationToken.None));

        Assert.Equal("tenant.not_found", error.Message);
    }
}
