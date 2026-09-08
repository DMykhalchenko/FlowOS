// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Account;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #5405 — two production accounts stored their number in local Ukrainian form (<c>0XXXXXXXXX</c>)
/// rather than the canonical <c>+380XXXXXXXXX</c> every lookup compares against.
/// </summary>
/// <remarks>
/// The first test asserts the CONSEQUENCE before the fix, not just the string afterwards, because the
/// string on its own reads as tidying. A canonical-value lookup — the exact shape of #5401's
/// duplicate guard, <c>u.PhoneNumber == phoneKey.Value</c> — misses the legacy row entirely, and a
/// miss is indistinguishable from "no such account": that is how the guard added to PREVENT a duplicate
/// account would have let one be created for a number somebody already holds.
///
/// What these do NOT prove: the store is EF's in-memory provider (see AccountKeyIsThePhoneTests for
/// why that matters), so nothing here exercises a database index or constraint. The subject is the
/// normalization's own decisions, which is where the judgement lives.
/// </remarks>
public sealed class LegacyPhoneNumberNormalizationTests : IClassFixture<AccountKeyWebFactory>
{
    private readonly AccountKeyWebFactory _factory;

    public LegacyPhoneNumberNormalizationTests(AccountKeyWebFactory factory) => _factory = factory;

    [Fact]
    public async Task ALocalFormatNumber_IsInvisibleToACanonicalLookup_UntilNormalized()
    {
        const string local = "0633401101";
        var canonical = AccountPhoneKey.Create(local).Value;
        Assert.Equal("+380633401101", canonical);

        var id = await CreateEmailKeyedAccountStoringAsync("legacy.local@example.com", local, confirmed: false);

        // The premise, asserted rather than assumed: the row really does hold the un-canonical value,
        // and the lookup every phone-keyed code path performs really does miss it. Without this the
        // test could pass against a fixture that silently stored the canonical form all along.
        Assert.Equal(local, await StoredNumberAsync(id));
        Assert.Equal(0, await CountByCanonicalAsync(canonical));

        await RunNormalizationAsync();

        Assert.Equal(canonical, await StoredNumberAsync(id));
        Assert.Equal(1, await CountByCanonicalAsync(canonical));
    }

    /// The confirmation is not re-earned by being rewritten. `SetPhoneNumberAsync` would have reset it,
    /// which is right for a number a person just typed and wrong for the same number in a new spelling.
    [Fact]
    public async Task NormalizingANumber_KeepsItsConfirmedState()
    {
        var id = await CreateEmailKeyedAccountStoringAsync("legacy.confirmed@example.com", "0937694539", confirmed: true);

        await RunNormalizationAsync();

        Assert.Equal("+380937694539", await StoredNumberAsync(id));
        Assert.True(await IsConfirmedAsync(id));
    }

    [Fact]
    public async Task AnAlreadyCanonicalNumber_IsLeftExactlyAsItIs()
    {
        const string canonical = "+380965370850";
        var id = await CreateEmailKeyedAccountStoringAsync("already.canonical@example.com", canonical, confirmed: false);

        await RunNormalizationAsync();
        await RunNormalizationAsync();

        Assert.Equal(canonical, await StoredNumberAsync(id));
    }

    /// The conservative branch, and the one worth having a test for: normalizing would land this row on
    /// a number another account already holds. Merging two accounts is a person's decision, so the row
    /// is left alone — a startup task that silently created two accounts answering to one identifier
    /// would be the very defect #5401 exists to prevent, arriving through the fix for it.
    [Fact]
    public async Task ANumberWhoseCanonicalFormIsAlreadyHeld_IsLeftForAPersonToResolve()
    {
        const string canonical = "+380671857333";
        await CreateEmailKeyedAccountStoringAsync("holder@example.com", canonical, confirmed: true);
        var legacyId = await CreateEmailKeyedAccountStoringAsync("collides@example.com", "0671857333", confirmed: false);

        await RunNormalizationAsync();

        Assert.Equal("0671857333", await StoredNumberAsync(legacyId));
        Assert.Equal(1, await CountByCanonicalAsync(canonical));
    }

    private async Task RunNormalizationAsync()
    {
        using var scope = _factory.Services.CreateScope();
        await LegacyPhoneNumberNormalization.RunAsync(
            scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>(),
            NullLogger.Instance,
            CancellationToken.None);
    }

    /// The legacy shape, reached by EDITING rather than building: CreatePlatformUser cannot construct a
    /// non-canonical number or a non-phone UserName at all, which is #5135 working as intended — the
    /// rows this class is about predate it.
    private async Task<Guid> CreateEmailKeyedAccountStoringAsync(string email, string stored, bool confirmed)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create(stored));
        var created = await users.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));

        user.UserName = email;
        user.NormalizedUserName = email.ToUpperInvariant();
        user.Email = email;
        user.PhoneNumber = stored;
        user.PhoneNumberConfirmed = confirmed;
        var updated = await users.UpdateAsync(user);
        Assert.True(updated.Succeeded, string.Join("; ", updated.Errors.Select(e => e.Description)));

        return user.Id;
    }

    private async Task<string?> StoredNumberAsync(Guid id)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await users.FindByIdAsync(id.ToString());
        Assert.NotNull(user);
        return user!.PhoneNumber;
    }

    private async Task<bool> IsConfirmedAsync(Guid id)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await users.FindByIdAsync(id.ToString());
        Assert.NotNull(user);
        return user!.PhoneNumberConfirmed;
    }

    // Deliberately the exact predicate #5401's duplicate guard uses, so this measures that guard's
    // blind spot rather than a paraphrase of it.
    private async Task<int> CountByCanonicalAsync(string canonical)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        return await Task.FromResult(users.Users.Count(u => u.PhoneNumber == canonical));
    }
}
