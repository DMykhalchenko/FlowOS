// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.Events;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.CRM.Domain;

// CRM audit test gaps (docs/audit/crm-audit.md, matrix rows M05, M07, M09, M18): guards that existed in Client
// with no test that fails when they are removed. Every assertion names the exact error key.
public sealed class ClientGuardGapTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private static Client AReachableClient() =>
        Client.Create(Tenant, "Ana", "Doe", "ana@example.com", "+380501234567", gdprConsentGiven: true);

    // --- M05: UpdateProfile requires a name ---

    [Fact]
    public void UpdateProfile_ACardWithNoLastName_IsRenamedWithoutOne()
    {
        var client = Client.CreateLinked(Tenant, new PlatformActorId(Guid.NewGuid()), email: null, phone: "+380501234567");
        Assert.Equal("+380501234567", client.FirstName);

        client.UpdateProfile("Olena", "", email: null, phone: "+380501234567");

        Assert.Equal("Olena", client.FirstName);
        Assert.Equal(string.Empty, client.LastName);
    }

    [Theory]
    [InlineData(null, "Doe")]
    [InlineData("", "Doe")]
    [InlineData("   ", "Doe")]
    [InlineData("Ana", null)]
    [InlineData("Ana", "")]
    [InlineData("Ana", "   ")]
    public void UpdateProfile_MissingName_Throws(string? firstName, string? lastName)
    {
        var client = AReachableClient();

        var ex = Assert.Throws<InvalidOperationException>(
            () => client.UpdateProfile(firstName!, lastName!, "ana@example.com", "+380501234567"));

        Assert.Equal("crm.client_name_required", ex.Message);
    }

    // --- M07: UpdateProfile contact must parse ---

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("missing@")]
    [InlineData("Display Name <ana@example.com>")]
    public void UpdateProfile_InvalidEmail_Throws_AndChangesNothing(string email)
    {
        var client = AReachableClient();

        var ex = Assert.Throws<InvalidOperationException>(
            () => client.UpdateProfile("Olena", "Koval", email, "+380509999999"));

        Assert.Equal("crm.client_email_invalid", ex.Message);
        Assert.Equal("Ana", client.FirstName);
        Assert.Equal("ana@example.com", client.Email);
        Assert.Equal("+380501234567", client.Phone);
    }

    [Theory]
    [InlineData("not-a-phone")]
    [InlineData("12345")]
    public void UpdateProfile_InvalidPhone_Throws_AndChangesNothing(string phone)
    {
        var client = AReachableClient();

        var ex = Assert.Throws<InvalidOperationException>(
            () => client.UpdateProfile("Olena", "Koval", "olena@example.com", phone));

        Assert.Equal("crm.client_phone_invalid", ex.Message);
        Assert.Equal("Ana", client.FirstName);
        Assert.Equal("ana@example.com", client.Email);
        Assert.Equal("+380501234567", client.Phone);
    }

    // --- M09: phone validation at the other entry points ---

    [Theory]
    [InlineData("not-a-phone")]
    [InlineData("12345")]
    public void CreateLinked_InvalidPhone_Throws(string phone)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => Client.CreateLinked(Tenant, PlatformActorId.New(), "student@example.com", phone: phone));

        Assert.Equal("crm.client_phone_invalid", ex.Message);
    }

    [Theory]
    [InlineData("not-a-phone")]
    [InlineData("12345")]
    public void Link_InvalidActorPhone_OnClientWithoutPhone_Throws(string phone)
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);

        var ex = Assert.Throws<InvalidOperationException>(() => client.Link(PlatformActorId.New(), phone));

        Assert.Equal("crm.client_phone_invalid", ex.Message);
    }

    [Theory]
    [InlineData("not-a-phone")]
    [InlineData("12345")]
    public void CanonicalizePhone_InvalidValue_OnClientWithPhone_Throws_AndKeepsThePhone(string phone)
    {
        var client = AReachableClient();

        var ex = Assert.Throws<InvalidOperationException>(() => client.CanonicalizePhone(phone));

        Assert.Equal("crm.client_phone_invalid", ex.Message);
        Assert.Equal("+380501234567", client.Phone);
    }

    // --- M18: account-merge re-point (DEC-137 §4/§6) ---

    [Fact]
    public void MoveLinkedActorOnMerge_RepointsTheLink_AndRecordsWhoseItWas()
    {
        var retired = PlatformActorId.New();
        var survivor = PlatformActorId.New();
        var client = Client.CreateLinked(Tenant, retired, "student@example.com");

        client.MoveLinkedActorOnMerge(survivor);

        Assert.Equal(survivor, client.LinkedActorId);
        var evt = Assert.Single(client.DomainEvents.OfType<ClientLinkedActorMovedOnMerge>());
        Assert.Equal(Tenant, evt.TenantId);
        Assert.Equal(client.Id, evt.ClientId);
        Assert.Equal(survivor, evt.ActorId);
        Assert.Equal(retired, evt.PreviousActorId);
    }

    [Fact]
    public void MoveLinkedActorOnMerge_OnAnUnlinkedClient_LinksItAndReportsNoPreviousOwner()
    {
        var survivor = PlatformActorId.New();
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);

        client.MoveLinkedActorOnMerge(survivor);

        Assert.Equal(survivor, client.LinkedActorId);
        var evt = Assert.Single(client.DomainEvents.OfType<ClientLinkedActorMovedOnMerge>());
        Assert.Equal(survivor, evt.PreviousActorId);
    }

    [Fact]
    public void MoveLinkedActorOnMerge_IsNotBlockedByTheAntiCaptureRefusalOfLink()
    {
        var client = Client.CreateLinked(Tenant, PlatformActorId.New(), "student@example.com");
        var other = PlatformActorId.New();

        Assert.Throws<InvalidOperationException>(() => client.Link(other));
        client.MoveLinkedActorOnMerge(other);

        Assert.Equal(other, client.LinkedActorId);
    }
}
