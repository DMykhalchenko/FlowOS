// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Web.Platform;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #5977 / DEC-138 §3–§4 — granting and revoking platform roles, against the real Identity stores and the real
/// audit trail (EF in-memory, so what this does NOT prove is the database transaction itself: that the staged
/// audit row and the role row commit together rests on both sharing one <c>PlatformDbContext</c>, which the
/// client's scope guarantees but the in-memory provider cannot show failing).
/// </summary>
/// <remarks>
/// A fresh host per test: the last-Owner rule reads the whole store, so tests sharing one would count each
/// other's Owners.
/// </remarks>
public sealed class PlatformRolesAdminClientTests : IAsyncLifetime, IAsyncDisposable
{
    private readonly AccountKeyWebFactory _factory = new();
    private int _phone = 500000100;

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    ValueTask IAsyncDisposable.DisposeAsync() => new(DisposeAsync());

    [Fact]
    public async Task AnAdmin_MayNotGrantAdmin_AndNothingIsWritten()
    {
        var admin = await UserWithAsync(FlowOSRoles.PlatformAdmin);
        var target = await UserWithAsync();

        var result = await Client().GrantAsync(admin.ToString(), target, FlowOSRoles.PlatformAdmin, "why", CancellationToken.None);

        Assert.Equal(PlatformRolesAdminClient.ErrorNotAuthorized, result.Error);
        Assert.Empty(await RolesOf(target));
        Assert.Empty(await AuditEntries());
    }

    [Fact]
    public async Task AnAdmin_GrantsOperator_TheRoleIsHeld_AndOneAuditEntryNamesTheRoleAndReason()
    {
        var admin = await UserWithAsync(FlowOSRoles.PlatformAdmin);
        var target = await UserWithAsync();
        var stampBefore = await StampOf(target);

        var result = await Client().GrantAsync(admin.ToString(), target, FlowOSRoles.PlatformOperator, "  covers support shift ", CancellationToken.None);

        Assert.True(result.Ok, result.Error);
        Assert.Equal([FlowOSRoles.PlatformOperator], await RolesOf(target));
        var entry = Assert.Single(await AuditEntries());
        Assert.Equal(OperatorAuditActions.RolesGrant, entry.Action);
        Assert.Equal(target, entry.SubjectId);
        Assert.Equal(admin, entry.ActorId.Value);
        Assert.Equal($"{FlowOSRoles.PlatformOperator}: covers support shift", entry.Reason);
        Assert.NotEqual(stampBefore, await StampOf(target));
    }

    [Fact]
    public async Task AnOwner_MayGrantAdmin()
    {
        var owner = await UserWithAsync(FlowOSRoles.PlatformOwner);
        var target = await UserWithAsync();

        var result = await Client().GrantAsync(owner.ToString(), target, FlowOSRoles.PlatformAdmin, "second admin", CancellationToken.None);

        Assert.True(result.Ok, result.Error);
        Assert.Equal([FlowOSRoles.PlatformAdmin], await RolesOf(target));
    }

    [Fact]
    public async Task APersonHoldsOneRole_ASecondGrantIsRefused()
    {
        var admin = await UserWithAsync(FlowOSRoles.PlatformAdmin);
        var target = await UserWithAsync(FlowOSRoles.SupportAdmin);

        var result = await Client().GrantAsync(admin.ToString(), target, FlowOSRoles.PlatformOperator, "promote", CancellationToken.None);

        Assert.Equal(PlatformRolesAdminClient.ErrorAlreadyHolds, result.Error);
        Assert.Equal([FlowOSRoles.SupportAdmin], await RolesOf(target));
    }

    [Fact]
    public async Task ChangesRequireAReason()
    {
        var admin = await UserWithAsync(FlowOSRoles.PlatformAdmin);
        var target = await UserWithAsync();

        var result = await Client().GrantAsync(admin.ToString(), target, FlowOSRoles.SupportAdmin, "   ", CancellationToken.None);

        Assert.Equal(PlatformRolesAdminClient.ErrorReasonRequired, result.Error);
        Assert.Empty(await RolesOf(target));
    }

    [Theory]
    [InlineData(FlowOSRoles.SupportAdmin)]
    [InlineData(FlowOSRoles.PlatformOperator)]
    [InlineData(FlowOSRoles.Host)]
    public async Task ACallerBelowAdmin_MayNeitherListNorGrant(string callerRole)
    {
        var caller = await UserWithAsync(callerRole);
        var target = await UserWithAsync();

        Assert.Equal(PlatformRolesAdminClient.ErrorNotAuthorized, (await Client().ListHoldersAsync(caller.ToString(), CancellationToken.None)).Error);
        Assert.Equal(PlatformRolesAdminClient.ErrorNotAuthorized, (await Client().GrantAsync(caller.ToString(), target, FlowOSRoles.SupportAdmin, "x", CancellationToken.None)).Error);
        Assert.Empty(await RolesOf(target));
    }

    [Fact]
    public async Task AnAdmin_RevokesSupport_AndTheEntryIsARevoke()
    {
        var admin = await UserWithAsync(FlowOSRoles.PlatformAdmin);
        var target = await UserWithAsync(FlowOSRoles.SupportAdmin);

        var result = await Client().RevokeAsync(admin.ToString(), target, FlowOSRoles.SupportAdmin, "left the team", CancellationToken.None);

        Assert.True(result.Ok, result.Error);
        Assert.Empty(await RolesOf(target));
        Assert.Equal(OperatorAuditActions.RolesRevoke, Assert.Single(await AuditEntries()).Action);
    }

    [Fact]
    public async Task AnAdmin_MayNotRevokeAnAdmin()
    {
        var admin = await UserWithAsync(FlowOSRoles.PlatformAdmin);
        var other = await UserWithAsync(FlowOSRoles.PlatformAdmin);

        var result = await Client().RevokeAsync(admin.ToString(), other, FlowOSRoles.PlatformAdmin, "x", CancellationToken.None);

        Assert.Equal(PlatformRolesAdminClient.ErrorNotAuthorized, result.Error);
        Assert.Equal([FlowOSRoles.PlatformAdmin], await RolesOf(other));
    }

    [Fact]
    public async Task TheLastOwner_CannotBeRevoked_ButOneOfTwoCan()
    {
        var owner = await UserWithAsync(FlowOSRoles.PlatformOwner);

        var refused = await Client().RevokeAsync(owner.ToString(), owner, FlowOSRoles.PlatformOwner, "step down", CancellationToken.None);

        Assert.Equal(PlatformRolesAdminClient.ErrorLastOwner, refused.Error);
        Assert.Equal([FlowOSRoles.PlatformOwner], await RolesOf(owner));

        var second = await UserWithAsync(FlowOSRoles.PlatformOwner);
        var allowed = await Client().RevokeAsync(owner.ToString(), second, FlowOSRoles.PlatformOwner, "rotation", CancellationToken.None);

        Assert.True(allowed.Ok, allowed.Error);
        Assert.Empty(await RolesOf(second));
    }

    [Fact]
    public async Task RevokingARoleTheAccountDoesNotHold_IsRefused()
    {
        var admin = await UserWithAsync(FlowOSRoles.PlatformAdmin);
        var target = await UserWithAsync();

        var result = await Client().RevokeAsync(admin.ToString(), target, FlowOSRoles.SupportAdmin, "x", CancellationToken.None);

        Assert.Equal(PlatformRolesAdminClient.ErrorDoesNotHold, result.Error);
        Assert.Empty(await AuditEntries());
    }

    [Fact]
    public async Task TheHolderList_ShowsOneRowPerRoleHeld_HighestFirst()
    {
        var owner = await UserWithAsync(FlowOSRoles.PlatformOwner);
        await UserWithAsync(FlowOSRoles.SupportAdmin);

        var result = await Client().ListHoldersAsync(owner.ToString(), CancellationToken.None);

        Assert.True(result.Ok, result.Error);
        Assert.Equal(FlowOSRoles.PlatformOwner, result.Value!.ActorRole);
        Assert.Equal([FlowOSRoles.PlatformOwner, FlowOSRoles.SupportAdmin], result.Value.Holders.Select(h => h.Role));
        Assert.True(result.Value.Holders[0].IsSelf);
        Assert.Contains(await AuditEntries(), e => e.Action == OperatorAuditActions.RolesOpen);
    }

    // #11449 — two people of one rank and one display name keep one order (the account id), not the order the roles store happened to return them in.
    [Fact]
    public async Task TheHolderList_OfOneRankAndOneName_ReadsByTheAccountId()
    {
        var owner = await UserWithAsync(FlowOSRoles.PlatformOwner);
        var created = new List<Guid>();
        for (var i = 0; i < 20 && (created.Count < 4 || created.SequenceEqual(created.Order())); i++)
            created.Add(await UserWithEmailAsync("same.name@example.com", FlowOSRoles.SupportAdmin));

        var result = await Client().ListHoldersAsync(owner.ToString(), CancellationToken.None);

        Assert.True(result.Ok, result.Error);
        Assert.Equal(created.Order(), result.Value!.Holders.Where(h => h.Role == FlowOSRoles.SupportAdmin).Select(h => h.AccountId));
    }

    // DEC-319 (#7580): nobody gives a role — or the right «Юрист» — to himself; proven in the handler, whatever the page offers.
    [Theory]
    [InlineData(FlowOSRoles.PlatformLegal)]
    [InlineData(FlowOSRoles.PlatformOwner)]
    [InlineData(FlowOSRoles.PlatformAdmin)]
    [InlineData(FlowOSRoles.SupportAdmin)]
    public async Task ASelfGrant_IsRefused_AndNothingIsWritten(string role)
    {
        var owner = await UserWithAsync(FlowOSRoles.PlatformOwner);
        var rolesBefore = await RolesOf(owner);

        var result = await Client().GrantAsync(owner.ToString(), owner, role, "to myself", CancellationToken.None);

        Assert.Equal(PlatformRolesAdminClient.ErrorSelfGrant, result.Error);
        Assert.Equal(rolesBefore, await RolesOf(owner));
        Assert.Empty(await AuditEntries());
    }

    [Fact]
    public async Task AnOwner_GrantsTheRightLegalOverAGrade_BothAreHeld_AndTheGrantIsAuditedWithItsReason()
    {
        var owner = await UserWithAsync(FlowOSRoles.PlatformOwner);
        var support = await UserWithAsync(FlowOSRoles.SupportAdmin);

        var result = await Client().GrantAsync(owner.ToString(), support, FlowOSRoles.PlatformLegal, " the lawyer on duty ", CancellationToken.None);

        Assert.True(result.Ok, result.Error);
        Assert.Equivalent(new[] { FlowOSRoles.SupportAdmin, FlowOSRoles.PlatformLegal }, await RolesOf(support));
        var entry = Assert.Single(await AuditEntries());
        Assert.Equal(OperatorAuditActions.RolesGrant, entry.Action);
        Assert.Equal($"{FlowOSRoles.PlatformLegal}: the lawyer on duty", entry.Reason);
    }

    [Fact]
    public async Task TheRightLegal_IsGivenByAnOwnerOnly_AndTakenBackWithAReason()
    {
        var owner = await UserWithAsync(FlowOSRoles.PlatformOwner);
        var admin = await UserWithAsync(FlowOSRoles.PlatformAdmin);
        var target = await UserWithAsync(FlowOSRoles.SupportAdmin);

        var byAdmin = await Client().GrantAsync(admin.ToString(), target, FlowOSRoles.PlatformLegal, "why", CancellationToken.None);
        await Client().GrantAsync(owner.ToString(), target, FlowOSRoles.PlatformLegal, "on duty", CancellationToken.None);
        var twice = await Client().GrantAsync(owner.ToString(), target, FlowOSRoles.PlatformLegal, "again", CancellationToken.None);
        var noReason = await Client().RevokeAsync(owner.ToString(), target, FlowOSRoles.PlatformLegal, " ", CancellationToken.None);
        var revoked = await Client().RevokeAsync(owner.ToString(), target, FlowOSRoles.PlatformLegal, "shift over", CancellationToken.None);

        Assert.Equal(PlatformRolesAdminClient.ErrorNotAuthorized, byAdmin.Error);
        Assert.Equal(PlatformRolesAdminClient.ErrorAlreadyHolds, twice.Error);
        Assert.Equal(PlatformRolesAdminClient.ErrorReasonRequired, noReason.Error);
        Assert.True(revoked.Ok, revoked.Error);
        Assert.Equal([FlowOSRoles.SupportAdmin], await RolesOf(target));
        // The refused attempts wrote nothing: one grant and one revoke, each with its reason.
        var entries = await AuditEntries();
        Assert.Equivalent(new[] { OperatorAuditActions.RolesGrant, OperatorAuditActions.RolesRevoke }, entries.Select(e => e.Action));
        Assert.Contains(entries, e => e.Reason == $"{FlowOSRoles.PlatformLegal}: shift over");
    }

    private IPlatformRolesAdminClient Client() =>
        _factory.Services.CreateScope().ServiceProvider.GetRequiredService<IPlatformRolesAdminClient>();

    private async Task<Guid> UserWithAsync(params string[] roles)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var rolesManager = scope.ServiceProvider.GetRequiredService<RoleManager<FlowOSRole>>();

        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create($"+38{_phone++}"), $"u{_phone}@example.com");
        Assert.True((await users.CreateAsync(user)).Succeeded);
        foreach (var role in roles)
        {
            if (!await rolesManager.RoleExistsAsync(role))
                await rolesManager.CreateAsync(new FlowOSRole(role));
            Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);
        }

        return user.Id;
    }

    private async Task<Guid> UserWithEmailAsync(string email, string role)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var rolesManager = scope.ServiceProvider.GetRequiredService<RoleManager<FlowOSRole>>();

        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create($"+38{_phone++}"), email);
        Assert.True((await users.CreateAsync(user)).Succeeded);
        if (!await rolesManager.RoleExistsAsync(role))
            await rolesManager.CreateAsync(new FlowOSRole(role));
        Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);
        return user.Id;
    }

    private async Task<IReadOnlyList<string>> RolesOf(Guid userId)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        return [.. await users.GetRolesAsync((await users.FindByIdAsync(userId.ToString()))!)];
    }

    private async Task<string?> StampOf(Guid userId)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        return (await users.FindByIdAsync(userId.ToString()))!.SecurityStamp;
    }

    private async Task<IReadOnlyList<OperatorAuditEntry>> AuditEntries()
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<PlatformDbContext>()
            .Set<OperatorAuditEntry>().AsNoTracking().ToListAsync();
    }
}
