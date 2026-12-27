// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Admin;
using FlowOS.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// The plate of a space above its screen's title (boards Payments, DeskSpace): the space's logo where it has one, the monogram where it has none (#9143).
public sealed class SpacePlateTests : FlowOSTestContext
{
    private void GivenSpace(string name, string? logoRef)
    {
        var client = Substitute.For<IStudioSettingsClient>();
        client.GetAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<StudioSettingsDto?>(new StudioSettingsDto(name, null, null, null, null, "Europe/Kyiv", false, false, LogoRef: logoRef)));
        Services.RemoveAll<IStudioSettingsClient>();
        Services.AddSingleton(client);
    }

    [Fact]
    public void ASpaceWithALogo_DrawsTheLogoInTheMonogramSlot()
    {
        GivenSpace("Синтез", "logo-ref");

        var cut = Render<SpacePlate>(p => p.Add(c => c.Tenant, new TenantId(Guid.NewGuid())));

        Assert.Equal("/media/logo-ref", cut.Find(".sp-mono img.sp-logo").GetAttribute("src"));
        Assert.Equal("Синтез", cut.Find(".sp-name").TextContent);
    }

    [Fact]
    public void ASpaceWithoutALogo_KeepsTheMonogram()
    {
        GivenSpace("Простір Дихання", null);

        var cut = Render<SpacePlate>(p => p.Add(c => c.Tenant, new TenantId(Guid.NewGuid())));

        Assert.Empty(cut.FindAll(".sp-mono img"));
        Assert.Equal("ПД", cut.Find(".sp-mono").TextContent.Trim());
    }

    // #13599 — board Leaders: the name alone, no monogram.
    [Fact]
    public void ThePlainPlate_IsTheNameAlone()
    {
        GivenSpace("Простір Дихання", null);

        var cut = Render<SpacePlate>(p => p.Add(c => c.Tenant, new TenantId(Guid.NewGuid())).Add(c => c.Plain, true));

        Assert.Empty(cut.FindAll(".sp-mono"));
        Assert.Equal("Простір Дихання", cut.Find(".sp-plate--plain").TextContent.Trim());
    }
}
