// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.CRM.Domain;

// DEC-282 item 5 / DEC-133 — a phone the visitor typed on the path «без облікового запису» is flagged on the record, so the
// space sees «телефон не підтверджено» and the lookup by a verified phone can leave it out.
public sealed class ClientPhoneUnconfirmedTests
{
    private static readonly TenantId Tenant = TenantId.New();

    [Fact]
    public void ARecordIsConfirmedByDefault()
    {
        var client = Client.Create(Tenant, "Олена", "Коваль", null, "+380501234567", gdprConsentGiven: true);

        Assert.False(client.IsPhoneUnconfirmed);
    }

    [Fact]
    public void ATypedPhone_IsFlaggedOnTheRecord()
    {
        var client = Client.Create(
            Tenant, "Олена", string.Empty, null, "+380501234567", gdprConsentGiven: true,
            lastNameOptional: true, origin: ClientOrigin.Guest, phoneUnconfirmed: true);

        Assert.True(client.IsPhoneUnconfirmed);
        Assert.Equal("+380501234567", client.Phone);
    }

    [Fact]
    public void AFlagWithNoPhone_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Client.Create(
            Tenant, "Олена", "Коваль", "olena@example.com", null, gdprConsentGiven: true, phoneUnconfirmed: true));

        Assert.Equal("crm.unconfirmed_phone_requires_phone", ex.Message);
    }
}
