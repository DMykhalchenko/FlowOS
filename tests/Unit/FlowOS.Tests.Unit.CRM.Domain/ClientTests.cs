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
        var client = Client.Create(Tenant, "Ana", "Doe", " Ana.Doe@example.com ", gdprConsentGiven: true);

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
        var client = Client.Create(Tenant, "Ana", "Doe", "ANA@EXAMPLE.COM", gdprConsentGiven: true);

        Assert.Equal("ana@example.com", client.Email);
    }

    [Fact]
    public void Create_TrimsWhitespace()
    {
        var client = Client.Create(Tenant, "  Ana  ", "  Doe  ", "ana@example.com", "  +380501234567  ", gdprConsentGiven: true);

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
        var ex = Assert.Throws<InvalidOperationException>(() => Client.Create(Tenant, first, last, email, gdprConsentGiven: true));
        Assert.True(ex.Message is "crm.client_name_required" or "crm.client_email_required");
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("missing@")]
    [InlineData("Display Name <ana@example.com>")]
    public void Create_InvalidEmail_Throws(string email)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => Client.Create(Tenant, "Ana", "Doe", email, gdprConsentGiven: true));
        Assert.Equal("crm.client_email_invalid", ex.Message);
    }

    [Theory]
    [InlineData("not-a-phone")]
    [InlineData("12345")]
    public void Create_InvalidPhone_Throws(string phone)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => Client.Create(Tenant, "Ana", "Doe", "ana@example.com", phone, gdprConsentGiven: true));
        Assert.Equal("crm.client_phone_invalid", ex.Message);
    }

    [Fact]
    public void Create_DefaultStatus_IsActive()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        Assert.Equal(ClientStatus.Active, client.Status);
    }

    // --- Inactivate ---

    [Fact]
    public void Inactivate_ActiveClient_SetsInactiveAndRaisesEvent()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);

        client.Inactivate();

        Assert.Equal(ClientStatus.Inactive, client.Status);
        Assert.Single(client.DomainEvents.OfType<ClientInactivated>());
    }

    [Fact]
    public void Inactivate_AlreadyInactive_IsIdempotent()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        client.Inactivate();

        client.Inactivate();

        Assert.Single(client.DomainEvents.OfType<ClientInactivated>());
    }

    [Fact]
    public void Inactivate_BlockedClient_Throws()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        client.Block();

        var ex = Assert.Throws<InvalidOperationException>(() => client.Inactivate());
        Assert.Equal("crm.client_blocked", ex.Message);
    }

    // --- GDPR ---

    [Fact]
    public void Create_WithoutConsent_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: false));
        Assert.Equal("crm.gdpr_consent_required", ex.Message);
    }

    [Fact]
    public void Create_WithConsent_SetsConsentFields()
    {
        var before = DateTimeOffset.UtcNow;
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);

        Assert.True(client.GdprConsentGiven);
        Assert.NotNull(client.GdprConsentAt);
        Assert.True(client.GdprConsentAt >= before);
    }

    [Fact]
    public void Erase_AnonymisesPii_AndRaisesEvent()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", "+380501234567", gdprConsentGiven: true);

        client.Erase(DateTimeOffset.UtcNow);

        Assert.True(client.IsErased);
        Assert.Equal("[erased]", client.FirstName);
        Assert.Equal("[erased]", client.LastName);
        Assert.Equal("erased@flowos.invalid", client.Email);
        Assert.Null(client.Phone);
        Assert.Single(client.DomainEvents.OfType<ClientDataErased>());
    }

    [Fact]
    public void Erase_IsIdempotent()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        client.Erase(DateTimeOffset.UtcNow);

        client.Erase(DateTimeOffset.UtcNow);

        Assert.Single(client.DomainEvents.OfType<ClientDataErased>());
    }

    // --- Tenant isolation ---

    [Fact]
    public void Create_TenantId_PropagatesIntoEvent()
    {
        var tenant = TenantId.New();
        var client = Client.Create(tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);

        var evt = Assert.Single(client.DomainEvents.OfType<ClientCreated>());
        Assert.Equal(tenant, evt.TenantId);
        Assert.Equal(tenant, client.TenantId);
    }

    [Fact]
    public void UpdateProfile_ChangesContactDetails()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);

        client.UpdateProfile("Olena", "Koval", "Olena@Example.COM", "+380501234567");

        Assert.Equal("Olena", client.FirstName);
        Assert.Equal("Koval", client.LastName);
        Assert.Equal("olena@example.com", client.Email);
        Assert.Equal("+380501234567", client.Phone);
    }

    [Fact]
    public void UpdateProfile_ErasedClient_Throws()
    {
        var client = Client.Create(Tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        client.Erase(DateTimeOffset.UtcNow);

        Assert.Throws<InvalidOperationException>(() =>
            client.UpdateProfile("Olena", "Koval", "olena@example.com", null));
    }
}
