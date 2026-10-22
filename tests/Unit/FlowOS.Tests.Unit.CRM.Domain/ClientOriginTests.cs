// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.CRM.Domain;

// DEC-277 D27-S1 (#8286, step 2) — where a person came from is fixed when the record is created.
public sealed class ClientOriginTests
{
    private static readonly TenantId Tenant = TenantId.New();

    [Fact]
    public void Create_RecordsTheOriginItIsGiven_AndNoneByDefault()
    {
        var typedIn = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true, origin: ClientOrigin.Manual);
        var unspecified = Client.Create(Tenant, "Bo", "Roe", "bo@example.com", gdprConsentGiven: true);

        Assert.Equal(ClientOrigin.Manual, typedIn.Origin);
        Assert.Null(unspecified.Origin);
    }

    [Fact]
    public void CreateLinked_RecordsTheOriginItIsGiven()
    {
        var client = Client.CreateLinked(Tenant, PlatformActorId.New(), "ana@example.com", origin: ClientOrigin.ConductorPhone);

        Assert.Equal(ClientOrigin.ConductorPhone, client.Origin);
    }

    [Fact]
    public void AnAnonymousVisitor_IsAGuest()
    {
        Assert.Equal(ClientOrigin.Guest, Client.CreateAnonymousVisitor(Tenant).Origin);
    }

    [Fact]
    public void Link_LeavesTheOriginAlone()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true, origin: ClientOrigin.Manual);

        client.Link(PlatformActorId.New());

        Assert.Equal(ClientOrigin.Manual, client.Origin);
    }

    // #8286 step 2b — an EMPTY origin is filled from facts; a recorded one is never overwritten and an erased client is left alone.
    [Fact]
    public void RecordOriginIfUnknown_FillsOnlyAnEmptyOrigin()
    {
        var empty = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        var recorded = Client.Create(Tenant, "Bo", "Roe", "bo@example.com", gdprConsentGiven: true, origin: ClientOrigin.Manual);

        Assert.True(empty.RecordOriginIfUnknown(ClientOrigin.Booking));
        Assert.False(recorded.RecordOriginIfUnknown(ClientOrigin.Booking));
        Assert.False(empty.RecordOriginIfUnknown(ClientOrigin.Membership));   // already filled by the first call

        Assert.Equal(ClientOrigin.Booking, empty.Origin);
        Assert.Equal(ClientOrigin.Manual, recorded.Origin);
    }

    [Fact]
    public void RecordOriginIfUnknown_LeavesAnErasedClientAlone()
    {
        var erased = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        erased.Erase(DateTimeOffset.UtcNow);

        Assert.False(erased.RecordOriginIfUnknown(ClientOrigin.Booking));
        Assert.Null(erased.Origin);
    }

    // A string in the database: appending a value later renumbers nothing, and a renamed member is the one
    // change that would relabel stored rows — pinned so it is a decision, not an accident.
    [Theory]
    [InlineData(ClientOrigin.Booking, "Booking")]
    [InlineData(ClientOrigin.ConductorPhone, "ConductorPhone")]
    [InlineData(ClientOrigin.Guest, "Guest")]
    [InlineData(ClientOrigin.Manual, "Manual")]
    [InlineData(ClientOrigin.Membership, "Membership")]
    public void TheStoredNames_AreStable(ClientOrigin origin, string stored)
    {
        Assert.Equal(stored, origin.ToString());
    }
}
