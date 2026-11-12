// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Tenants;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #10222 / DEC-401 — the ONE predicate behind every public list and the anonymous 404: a studio is withheld while a
// MARKED review account belongs to it. Derived from the account, so it can never disagree with it. Each case that
// withholds has its control that does not, so the assertions cannot be explained by a query that returns everything.
public sealed class WithheldTenantsTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 12, 0, 0, TimeSpan.Zero);

    private static PlatformDbContext NewDb(string name) =>
        new(new DbContextOptionsBuilder<PlatformDbContext>().UseInMemoryDatabase(name).Options);

    private static FlowOSUser TenantUser(TenantId tenant, string email, string phone)
    {
        var user = FlowOSUser.CreateTenantUser(AccountPhoneKey.Create(phone), tenant, email);
        user.PasswordHash = "hash";
        return user;
    }

    [Fact]
    public async Task AStudioOfAMarkedReviewAccount_IsWithheld_AndAnOrdinaryStudioIsNot()
    {
        await using var db = NewDb(nameof(AStudioOfAMarkedReviewAccount_IsWithheld_AndAnOrdinaryStudioIsNot));
        var review = TenantId.New();
        var ordinary = TenantId.New();
        var reviewer = TenantUser(review, "reviewer@example.com", "+380501110001");
        reviewer.MarkAsReviewAccount(Now, Now.AddDays(30));
        db.Users.AddRange(reviewer, TenantUser(ordinary, "teacher@example.com", "+380501110002"));
        await db.SaveChangesAsync();

        var withheld = await new WithheldTenants(db).WithheldAmongAsync([review, ordinary, TenantId.New()], CancellationToken.None);

        Assert.Equal([review], withheld);
    }

    [Fact]
    public async Task AnExpiredReviewAccountsStudio_StaysWithheld_ALapseNeverPublishesAnything()
    {
        await using var db = NewDb(nameof(AnExpiredReviewAccountsStudio_StaysWithheld_ALapseNeverPublishesAnything));
        var tenant = TenantId.New();
        var reviewer = TenantUser(tenant, "reviewer@example.com", "+380501110003");
        reviewer.MarkAsReviewAccount(Now.AddDays(-40), Now.AddDays(-10));
        db.Users.Add(reviewer);
        await db.SaveChangesAsync();

        Assert.True(await new WithheldTenants(db).IsWithheldAsync(tenant, CancellationToken.None));
    }

    [Fact]
    public async Task ARevokedReviewAccountsStudio_IsNoLongerWithheld()
    {
        await using var db = NewDb(nameof(ARevokedReviewAccountsStudio_IsNoLongerWithheld));
        var tenant = TenantId.New();
        var reviewer = TenantUser(tenant, "reviewer@example.com", "+380501110004");
        reviewer.MarkAsReviewAccount(Now, Now.AddDays(30));
        db.Users.Add(reviewer);
        await db.SaveChangesAsync();
        var store = new WithheldTenants(db);
        Assert.True(await store.IsWithheldAsync(tenant, CancellationToken.None));

        reviewer.RevokeReviewAccount();
        await db.SaveChangesAsync();

        Assert.False(await store.IsWithheldAsync(tenant, CancellationToken.None));
        Assert.Empty(await store.WithheldAmongAsync([tenant], CancellationToken.None));
    }

    [Fact]
    public async Task OnlyTheReviewAccountOfAStudio_IsItsReviewAccount()
    {
        await using var db = NewDb(nameof(OnlyTheReviewAccountOfAStudio_IsItsReviewAccount));
        var tenant = TenantId.New();
        var reviewer = TenantUser(tenant, "reviewer@example.com", "+380501110005");
        reviewer.MarkAsReviewAccount(Now, Now.AddDays(30));
        var colleague = TenantUser(tenant, "colleague@example.com", "+380501110006");
        db.Users.AddRange(reviewer, colleague);
        await db.SaveChangesAsync();
        var store = new WithheldTenants(db);

        Assert.True(await store.IsReviewAccountOfAsync(tenant, reviewer.Id, CancellationToken.None));
        Assert.False(await store.IsReviewAccountOfAsync(tenant, colleague.Id, CancellationToken.None));
        Assert.False(await store.IsReviewAccountOfAsync(TenantId.New(), reviewer.Id, CancellationToken.None));
    }

    [Fact]
    public async Task NoCandidates_AreNoneWithheld_WithoutAQuery()
    {
        await using var db = NewDb(nameof(NoCandidates_AreNoneWithheld_WithoutAQuery));

        Assert.Empty(await new WithheldTenants(db).WithheldAmongAsync([], CancellationToken.None));
    }
}
