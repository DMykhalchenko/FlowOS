// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// #6957 / DEC-165 — the format and room link the studio's create form opens with.
public sealed class TenantDefaultClassTests
{
    private const string Room = "https://meet.example.com/studio-room";

    private static Tenant MakeTenant() => Tenant.Create(new TenantId(Guid.NewGuid()), "Studio A", "studio-a");

    [Fact]
    public void NewTenant_HasNoDefaults()
    {
        var tenant = MakeTenant();

        Assert.Null(tenant.DefaultClassFormat);
        Assert.Null(tenant.DefaultMeetingLink);
    }

    [Fact]
    public void SetDefaultClassFormat_StoresAndClears()
    {
        var tenant = MakeTenant();

        tenant.SetDefaultClassFormat(ClassFormat.Online);
        Assert.Equal(ClassFormat.Online, tenant.DefaultClassFormat);

        tenant.SetDefaultClassFormat(null);
        Assert.Null(tenant.DefaultClassFormat);
    }

    [Fact]
    public void SetDefaultMeetingLink_StoresTheValidatedLink()
    {
        var tenant = MakeTenant();

        tenant.SetDefaultMeetingLink("  " + Room + " ");

        Assert.Equal(Room, tenant.DefaultMeetingLink);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void SetDefaultMeetingLink_BlankClears(string? blank)
    {
        var tenant = MakeTenant();
        tenant.SetDefaultMeetingLink(Room);

        tenant.SetDefaultMeetingLink(blank);

        Assert.Null(tenant.DefaultMeetingLink);
    }

    [Theory]
    [InlineData("http://meet.example.com/room")]
    [InlineData("https://localhost/room")]
    [InlineData("https://meet.example.com:8443/room")]
    [InlineData("not a link")]
    public void SetDefaultMeetingLink_RefusesWhatTheSlotRefuses(string link)
    {
        var tenant = MakeTenant();

        var ex = Assert.Throws<InvalidOperationException>(() => tenant.SetDefaultMeetingLink(link));

        Assert.Equal("schedule.meeting_link_invalid", ex.Message);
        Assert.Null(tenant.DefaultMeetingLink);
    }

    [Fact]
    public void ChangingTheDefaults_RaisesNoDomainEvent()
    {
        var tenant = MakeTenant();
        tenant.ClearDomainEvents();

        tenant.SetDefaultClassFormat(ClassFormat.Online);
        tenant.SetDefaultMeetingLink(Room);

        Assert.Empty(tenant.DomainEvents);
    }
}
