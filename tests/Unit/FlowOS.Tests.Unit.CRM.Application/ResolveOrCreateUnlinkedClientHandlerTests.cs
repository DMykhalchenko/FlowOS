// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using Xunit;

namespace FlowOS.Tests.Unit.CRM.Application;

// #6213 — checkbox-OFF branch: an unauthenticated visitor who declines registration. Mirrors
// ResolveOrCreateLinkedClientHandlerTests' shape, keyed by phone instead of PlatformActorId since there is
// no actor to resolve by.
public sealed class ResolveOrCreateUnlinkedClientHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();

    [Fact]
    public async Task NoExistingMatch_CreatesAnUnlinkedClient()
    {
        var clients = new FakeClientRepository();

        var id = await new ResolveOrCreateUnlinkedClientHandler(clients).HandleAsync(
            new ResolveOrCreateUnlinkedClientCommand(Tenant, "Олена", "Коваль", "+380501234567", GdprConsentGiven: true),
            CancellationToken.None);

        var client = await clients.FindAsync(id, Tenant, CancellationToken.None);
        Assert.Null(client!.LinkedActorId);
        Assert.Equal("+380501234567", client.Phone);
        Assert.Equal(Tenant, client.TenantId);
    }

    // The dedup key this command exists for: a returning visitor resubmitting the form (retry, page
    // refresh) must land on the same Client, or Booking's per-ClientId duplicate-active-booking guard
    // would never see the prior attempt.
    [Fact]
    public async Task RepeatSubmission_ReturnsTheSameClient()
    {
        var clients = new FakeClientRepository();
        var handler = new ResolveOrCreateUnlinkedClientHandler(clients);
        var command = new ResolveOrCreateUnlinkedClientCommand(Tenant, "Олена", "Коваль", "+380501234567", GdprConsentGiven: true);

        var first = await handler.HandleAsync(command, CancellationToken.None);
        var again = await handler.HandleAsync(command, CancellationToken.None);

        Assert.Equal(first, again);
    }

    // Two phone-only visitors in one studio — the same coverage concern ResolveOrCreateLinkedClientHandlerTests
    // carries for the linked branch, here for the phone-keyed dedup lookup instead of the email one.
    [Fact]
    public async Task TwoVisitors_EachGetTheirOwnClient()
    {
        var clients = new FakeClientRepository();
        var handler = new ResolveOrCreateUnlinkedClientHandler(clients);

        var first = await handler.HandleAsync(
            new ResolveOrCreateUnlinkedClientCommand(Tenant, "Олена", "Коваль", "+380501234567", GdprConsentGiven: true),
            CancellationToken.None);
        var second = await handler.HandleAsync(
            new ResolveOrCreateUnlinkedClientCommand(Tenant, "Іван", "Петренко", "+380671234567", GdprConsentGiven: true),
            CancellationToken.None);

        Assert.NotEqual(first, second);
    }

    // An ambiguous match (phone carries no uniqueness constraint, unlike email) must never guess which
    // existing record is "the same person" — the same non-guess principle TelegramContactSharedHandler
    // already applies to binding, here applied to creation: a fresh record is safer than silently
    // attaching a stranger's booking history to a studio-entered duplicate.
    [Fact]
    public async Task AmbiguousMatch_CreatesAFreshClientRatherThanGuessing()
    {
        var clients = new FakeClientRepository();
        var handler = new ResolveOrCreateUnlinkedClientHandler(clients);
        var duplicateEntry = new ResolveOrCreateUnlinkedClientCommand(Tenant, "Олена", "Коваль", "+380501234567", GdprConsentGiven: true);

        var studioTypedDuplicateOne = await handler.HandleAsync(duplicateEntry, CancellationToken.None);
        // Simulate a second, studio-entered record sharing the same phone by creating one directly.
        var studioTypedDuplicateTwo = await new CreateClientHandler(clients).HandleAsync(
            new CreateClientCommand(Tenant, "Олена", "Коваль", null, "+380501234567", GdprConsentGiven: true),
            CancellationToken.None);
        Assert.NotEqual(studioTypedDuplicateOne.Value, studioTypedDuplicateTwo.Id);

        var resolved = await handler.HandleAsync(duplicateEntry, CancellationToken.None);

        Assert.NotEqual(studioTypedDuplicateOne, resolved);
        Assert.NotEqual(studioTypedDuplicateTwo.Id, resolved.Value);
    }
}
