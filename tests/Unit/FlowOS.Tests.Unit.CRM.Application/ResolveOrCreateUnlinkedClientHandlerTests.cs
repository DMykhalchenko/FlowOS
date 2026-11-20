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

    // #6238 — pins the invariant that let a caller ship the bug in the first place: the command's own
    // default (omitted GdprConsentGiven) must refuse, not silently create. FlowOS#6238 found this live
    // on prod — BookingPage.razor's VerifyAndBookGuestAsync never passed the flag, so Client.Create's
    // own guard (Client.cs:89) refused EVERY new guest on the checkbox-OFF path. This test does not
    // catch that specific caller mistake recurring (only a component-level test on BookingPage itself
    // would); it pins the domain contract the caller is supposed to honour, so a reader checking "what
    // does the default do" gets an answer without having to trace it through Client.Create by hand.
    [Fact]
    public async Task ConsentNotGiven_RefusesRatherThanCreating()
    {
        var clients = new FakeClientRepository();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ResolveOrCreateUnlinkedClientHandler(clients).HandleAsync(
                new ResolveOrCreateUnlinkedClientCommand(Tenant, "Олена", "Коваль", "+380501234567"),
                CancellationToken.None));

        Assert.Equal("crm.gdpr_consent_required", ex.Message);
    }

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

    [Fact]
    public async Task SingleWordName_CreatesAClientWithNoLastName()
    {
        var clients = new FakeClientRepository();

        var id = await new ResolveOrCreateUnlinkedClientHandler(clients).HandleAsync(
            new ResolveOrCreateUnlinkedClientCommand(Tenant, "Олена", string.Empty, "+380501234567", GdprConsentGiven: true),
            CancellationToken.None);

        var client = await clients.FindAsync(id, Tenant, CancellationToken.None);
        Assert.Equal("Олена", client!.FirstName);
        Assert.Equal(string.Empty, client.LastName);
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
        // A second record sharing the phone, as already stored before the host's phone rule (#7486) — made directly, because the create handler now refuses it.
        var studioTypedDuplicateTwo = FlowOS.Modules.CRM.Domain.Aggregates.Client.Create(Tenant, "Олена", "Коваль", null, "+380501234567", gdprConsentGiven: true);
        await clients.AddAsync(studioTypedDuplicateTwo, CancellationToken.None);
        Assert.NotEqual(studioTypedDuplicateOne.Value, studioTypedDuplicateTwo.Id.Value);

        var resolved = await handler.HandleAsync(duplicateEntry, CancellationToken.None);

        Assert.NotEqual(studioTypedDuplicateOne, resolved);
        Assert.NotEqual(studioTypedDuplicateTwo.Id, resolved);
    }

    // DEC-282 item 5 / DEC-133 — «Записатися без облікового запису»: the phone was typed and nothing proved it, so the
    // record is flagged and the phone is not a dedup key, in either direction.
    [Fact]
    public async Task APathWithoutACode_CreatesAFlaggedClient_ThatSaysTheHostSeesItsPhoneUnconfirmed()
    {
        var clients = new FakeClientRepository();

        var id = await new ResolveOrCreateUnlinkedClientHandler(clients).HandleAsync(
            new ResolveOrCreateUnlinkedClientCommand(Tenant, "Олена", "Коваль", "+380501234567", GdprConsentGiven: true, PhoneConfirmed: false),
            CancellationToken.None);

        var client = await clients.FindAsync(id, Tenant, CancellationToken.None);
        Assert.True(client!.IsPhoneUnconfirmed);
        Assert.Equal("+380501234567", client.Phone);
        Assert.Null(client.LinkedActorId);
    }

    [Fact]
    public async Task AConfirmedClient_IsFlaggedNothing()
    {
        var clients = new FakeClientRepository();

        var id = await new ResolveOrCreateUnlinkedClientHandler(clients).HandleAsync(
            new ResolveOrCreateUnlinkedClientCommand(Tenant, "Олена", "Коваль", "+380501234567", GdprConsentGiven: true),
            CancellationToken.None);

        Assert.False((await clients.FindAsync(id, Tenant, CancellationToken.None))!.IsPhoneUnconfirmed);
    }

    [Fact]
    public async Task AnUnconfirmedPhone_NeverLinksToAnExistingClient_ItCreatesAnotherForTheHostToMerge()
    {
        var clients = new FakeClientRepository();
        var handler = new ResolveOrCreateUnlinkedClientHandler(clients);
        var existing = await handler.HandleAsync(
            new ResolveOrCreateUnlinkedClientCommand(Tenant, "Олена", "Коваль", "+380501234567", GdprConsentGiven: true),
            CancellationToken.None);

        var typed = await handler.HandleAsync(
            new ResolveOrCreateUnlinkedClientCommand(Tenant, "Хтось", string.Empty, "+380501234567", GdprConsentGiven: true, PhoneConfirmed: false),
            CancellationToken.None);

        Assert.NotEqual(existing, typed);
        Assert.False((await clients.FindAsync(existing, Tenant, CancellationToken.None))!.IsPhoneUnconfirmed);
    }

    [Fact]
    public async Task AVerifiedPhone_NeverLandsOnAnUnconfirmedRecord()
    {
        var clients = new FakeClientRepository();
        var handler = new ResolveOrCreateUnlinkedClientHandler(clients);
        var typed = await handler.HandleAsync(
            new ResolveOrCreateUnlinkedClientCommand(Tenant, "Хтось", string.Empty, "+380501234567", GdprConsentGiven: true, PhoneConfirmed: false),
            CancellationToken.None);

        var verified = await handler.HandleAsync(
            new ResolveOrCreateUnlinkedClientCommand(Tenant, "Олена", "Коваль", "+380501234567", GdprConsentGiven: true),
            CancellationToken.None);

        Assert.NotEqual(typed, verified);
        Assert.False((await clients.FindAsync(verified, Tenant, CancellationToken.None))!.IsPhoneUnconfirmed);
    }

    // A resubmission of the no-code form is not a dedup either: each is its own record and the host merges (DEC-277).
    [Fact]
    public async Task ARepeatedSubmissionWithoutACode_IsAnotherRecord_NotTheSameClient()
    {
        var clients = new FakeClientRepository();
        var handler = new ResolveOrCreateUnlinkedClientHandler(clients);
        var command = new ResolveOrCreateUnlinkedClientCommand(Tenant, "Олена", "Коваль", "+380501234567", GdprConsentGiven: true, PhoneConfirmed: false);

        var first = await handler.HandleAsync(command, CancellationToken.None);
        var again = await handler.HandleAsync(command, CancellationToken.None);

        Assert.NotEqual(first, again);
    }
}
