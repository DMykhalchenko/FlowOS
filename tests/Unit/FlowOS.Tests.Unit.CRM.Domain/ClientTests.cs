using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.Events;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.CRM.Domain;

public sealed class ClientTests
{
    private static readonly TenantId Tenant = TenantId.New();

    // --- Create ---

    [Fact]
    public void Create_ValidInput_RaisesClientCreatedEvent()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", " Ana.Doe@example.com ");

        var evt = Assert.Single(client.DomainEvents.OfType<ClientCreated>());
        Assert.Equal(Tenant, evt.TenantId);
        Assert.Equal(client.Id, evt.ClientId);
        Assert.Equal("ana.doe@example.com", evt.Email);
        Assert.Equal("Ana", evt.FirstName);
        Assert.Equal("Doe", evt.LastName);
    }

    [Fact]
    public void Create_NormalizesEmailToLowercase()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ANA@EXAMPLE.COM");

        Assert.Equal("ana@example.com", client.Email);
    }

    [Fact]
    public void Create_TrimsWhitespace()
    {
        var client = Client.Create(Tenant, "  Ana  ", "  Doe  ", "ana@example.com", "  +380501234567  ");

        Assert.Equal("Ana", client.FirstName);
        Assert.Equal("Doe", client.LastName);
        Assert.Equal("+380501234567", client.Phone);
    }

    [Theory]
    [InlineData("", "Doe", "ana@example.com")]
    [InlineData("   ", "Doe", "ana@example.com")]
    [InlineData("Ana", "", "ana@example.com")]
    [InlineData("Ana", "   ", "ana@example.com")]
    [InlineData("Ana", "Doe", "")]
    [InlineData("Ana", "Doe", "   ")]
    public void Create_MissingRequiredField_Throws(string first, string last, string email)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Client.Create(Tenant, first, last, email));
        Assert.True(ex.Message is "crm.client_name_required" or "crm.client_email_required");
    }

    [Fact]
    public void Create_DefaultStatus_IsActive()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com");
        Assert.Equal(ClientStatus.Active, client.Status);
    }

    // --- Inactivate ---

    [Fact]
    public void Inactivate_ActiveClient_SetsInactiveAndRaisesEvent()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com");

        client.Inactivate();

        Assert.Equal(ClientStatus.Inactive, client.Status);
        Assert.Single(client.DomainEvents.OfType<ClientInactivated>());
    }

    [Fact]
    public void Inactivate_AlreadyInactive_IsIdempotent()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com");
        client.Inactivate();

        client.Inactivate();

        Assert.Single(client.DomainEvents.OfType<ClientInactivated>());
    }

    [Fact]
    public void Inactivate_BlockedClient_Throws()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com");
        client.Block();

        var ex = Assert.Throws<InvalidOperationException>(() => client.Inactivate());
        Assert.Equal("crm.client_blocked", ex.Message);
    }

    // --- Tenant isolation ---

    [Fact]
    public void Create_TenantId_PropagatesIntoEvent()
    {
        var tenant = TenantId.New();
        var client = Client.Create(tenant, "Ana", "Doe", "ana@example.com");

        var evt = Assert.Single(client.DomainEvents.OfType<ClientCreated>());
        Assert.Equal(tenant, evt.TenantId);
        Assert.Equal(tenant, client.TenantId);
    }
}
