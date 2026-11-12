// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Identity;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #10222 / DEC-401 — making and ending a review account: email-keyed, no phone, 30 days, a password the policy
// accepts, one audit entry per act, and nothing saved when any rule refuses.
public sealed class ReviewAccountHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 12, 0, 0, TimeSpan.Zero);
    private const string Email = "reviewer@example.com";
    private const string Reason = "Meta App Review of pages_messaging";

    private sealed class FakeStore : IReviewAccountStore
    {
        public List<FlowOSUser> Users { get; } = [];
        public int Added { get; private set; }
        public int Saved { get; private set; }

        public Task<FlowOSUser?> FindByEmailAsync(string email, CancellationToken ct) =>
            Task.FromResult(Users.FirstOrDefault(u => string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase)));

        public Task<Guid?> FindPlatformOperatorIdAsync(string email, CancellationToken ct) => Task.FromResult<Guid?>(null);

        public Task<string> HashPasswordAsync(FlowOSUser user, string password, CancellationToken ct) =>
            password == "weak"
                ? throw new InvalidOperationException("user.review_account_password_rejected")
                : Task.FromResult("hash-of-" + password.Length);

        public Task AddAsync(FlowOSUser user, CancellationToken ct)
        {
            Users.Add(user);
            Added++;
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct)
        {
            Saved++;
            return Task.CompletedTask;
        }
    }

    private static (ReviewAccountHandler Handler, FakeStore Store, RecordingOperatorAuditRepository Audit) Build()
    {
        var store = new FakeStore();
        var audit = new RecordingOperatorAuditRepository();
        return (new ReviewAccountHandler(store, audit.Trail(), new FixedClock(Now)), store, audit);
    }

    private static CreateReviewAccountCommand Create(string email = Email, string reason = Reason, string password = "a-long-password") =>
        new(TestOperator.Context, email, reason, password);

    [Fact]
    public async Task Create_MakesAnEmailKeyedAccountWithNoPhone_ExpiringInThirtyDays()
    {
        var (handler, store, _) = Build();

        var created = await handler.CreateAsync(Create(), CancellationToken.None);

        var user = Assert.Single(store.Users);
        Assert.Equal(created.AccountId, user.Id);
        Assert.Equal(Email, user.UserName);
        Assert.Equal(Email, user.Email);
        Assert.Null(user.PhoneNumber);
        Assert.True(user.IsReviewAccount);
        Assert.Equal(Now.AddDays(30), created.ExpiresAt);
        Assert.Equal(Now.AddDays(30), user.ReviewAccountExpiresAt);
    }

    [Fact]
    public async Task Create_StoresTheHash_NeverThePlainPassword()
    {
        var (handler, store, _) = Build();

        await handler.CreateAsync(Create(password: "a-long-password"), CancellationToken.None);

        var hash = Assert.Single(store.Users).PasswordHash;
        Assert.Equal("hash-of-15", hash);
        Assert.DoesNotContain("a-long-password", hash);
    }

    [Fact]
    public async Task Create_StagesOneAuditEntry_ForTheNewAccount_WithTheReason()
    {
        var (handler, _, audit) = Build();

        var created = await handler.CreateAsync(Create(), CancellationToken.None);

        var entry = Assert.Single(audit.Entries);
        Assert.Equal(OperatorAuditActions.UsersReviewAccountCreate, entry.Action);
        Assert.Equal(created.AccountId, entry.SubjectId);
        Assert.Equal(Reason, entry.Reason);
        Assert.Equal(0, audit.SaveCount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Create_WithoutAReason_Throws_AndSavesNothing(string reason)
    {
        var (handler, store, audit) = Build();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.CreateAsync(Create(reason: reason), CancellationToken.None));

        Assert.Equal("user.review_account_reason_required", ex.Message);
        Assert.Empty(store.Users);
        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task Create_WithABlankPassword_Throws_AndSavesNothing()
    {
        var (handler, store, audit) = Build();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.CreateAsync(Create(password: ""), CancellationToken.None));

        Assert.Equal("user.review_account_password_required", ex.Message);
        Assert.Empty(store.Users);
        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task Create_WithAPasswordThePolicyRefuses_Throws_AndSavesNothing()
    {
        var (handler, store, audit) = Build();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.CreateAsync(Create(password: "weak"), CancellationToken.None));

        Assert.Equal("user.review_account_password_rejected", ex.Message);
        Assert.Empty(store.Users);
        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task Create_ForAnEmailThatIsAlreadyAnAccount_Throws_AndKeepsTheFirst()
    {
        var (handler, store, audit) = Build();
        await handler.CreateAsync(Create(), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.CreateAsync(Create(email: "REVIEWER@example.com"), CancellationToken.None));

        Assert.Equal("user.review_account_email_taken", ex.Message);
        Assert.Single(store.Users);
        Assert.Single(audit.Entries);
    }

    [Fact]
    public void TheCreateCommand_NeverPrintsThePassword()
    {
        var text = Create(password: "s3cret-value").ToString();

        Assert.DoesNotContain("s3cret-value", text);
        Assert.Contains(Email, text);
    }

    [Fact]
    public async Task Revoke_EndsTheExemption_AndStagesOneAuditEntry()
    {
        var (handler, store, audit) = Build();
        var created = await handler.CreateAsync(Create(), CancellationToken.None);

        await handler.RevokeAsync(new RevokeReviewAccountCommand(TestOperator.Context, Email, "review finished"), CancellationToken.None);

        Assert.False(Assert.Single(store.Users).IsReviewAccount);
        Assert.Equal(1, store.Saved);
        var entry = audit.Entries.Last();
        Assert.Equal(OperatorAuditActions.UsersReviewAccountRevoke, entry.Action);
        Assert.Equal(created.AccountId, entry.SubjectId);
    }

    [Fact]
    public async Task Revoke_ForAnUnknownEmail_Throws()
    {
        var (handler, _, audit) = Build();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.RevokeAsync(new RevokeReviewAccountCommand(TestOperator.Context, "nobody@example.com", Reason), CancellationToken.None));

        Assert.Equal("user.not_found", ex.Message);
        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task Revoke_ForAnOrdinaryAccount_Throws_AndAuditsNothing()
    {
        var (handler, store, audit) = Build();
        var ordinary = FlowOSUser.CreatePlatformUser(FlowOS.BuildingBlocks.Domain.Platform.AccountPhoneKey.Create("+380501234567"), Email);
        store.Users.Add(ordinary);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.RevokeAsync(new RevokeReviewAccountCommand(TestOperator.Context, Email, Reason), CancellationToken.None));

        Assert.Equal("user.not_review_account", ex.Message);
        Assert.Empty(audit.Entries);
    }
}
