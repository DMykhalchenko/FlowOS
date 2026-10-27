// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.CRM.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.CRM.Domain;

// AUD-CRM-013 (#8600) — ClientStatus is stored as an integer column, so its numbers are the stored contract.
public sealed class ClientStatusValueTests
{
    [Theory]
    [InlineData(ClientStatus.Active, 0)]
    [InlineData(ClientStatus.Inactive, 1)]
    [InlineData(ClientStatus.Blocked, 2)]
    public void Value_IsThePersistedOrdinal(ClientStatus status, int stored)
    {
        Assert.Equal(stored, (int)status);
    }

    [Fact]
    public void Values_AreExactlyTheThreePersistedOnes()
    {
        Assert.Equal(3, Enum.GetValues<ClientStatus>().Length);
    }
}
