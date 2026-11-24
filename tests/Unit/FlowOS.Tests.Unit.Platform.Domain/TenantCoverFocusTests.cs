// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

public sealed class TenantCoverFocusTests
{
    private static readonly TenantId Id = TenantId.New();

    private static MediaRef Photo() => MediaRef.From($"t.{Guid.NewGuid():N}.{Guid.NewGuid():N}");

    [Fact]
    public void SetCoverFocus_StoresThePoint_AndANewTenantStartsAtTheCentre()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");
        Assert.Equal(CoverFocus.Center, tenant.CoverFocus);

        tenant.AddGalleryItem(Photo());
        tenant.SetCoverFocus(CoverFocus.From(0, 1));

        Assert.Equal(0, tenant.CoverFocusX);
        Assert.Equal(1, tenant.CoverFocusY);
    }

    [Fact]
    public void SetCoverFocus_WithNoPhoto_Throws()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");

        var ex = Assert.Throws<InvalidOperationException>(() => tenant.SetCoverFocus(CoverFocus.From(0.5, 0.5)));

        Assert.Equal("tenant.cover_focus_no_cover", ex.Message);
    }

    [Fact]
    public void ANewCover_AfterAReorderOrARemoval_StartsAtTheCentre()
    {
        var tenant = Tenant.Create(Id, "Синтез", "syntez");
        var a = Photo();
        var b = Photo();
        tenant.AddGalleryItem(a);
        tenant.AddGalleryItem(b);

        tenant.SetCoverFocus(CoverFocus.From(0.2, 0.7));
        tenant.ReorderGallery([b, a]);
        Assert.Equal(CoverFocus.Center, tenant.CoverFocus);

        tenant.SetCoverFocus(CoverFocus.From(0.2, 0.7));
        tenant.RemoveGalleryItem(b);
        Assert.Equal(CoverFocus.Center, tenant.CoverFocus);
    }
}
