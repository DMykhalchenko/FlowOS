// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Account;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #10222 / DEC-401 — the host command a platform admin runs inside the image. What matters here is what the
// SHELL sees: exit codes, that the password (read from stdin) is never written back, and that a refusal is a
// non-zero exit with the error key, not a stack trace.
public sealed class ReviewAccountCommandTests
{
    private const string Password = "s3cret-passw0rd";
    private static readonly Guid OperatorId = Guid.Parse("0a0a0a0a-0000-4000-8000-00000000c0de");

    private sealed class FakeStore(bool operatorExists = true) : IReviewAccountStore
    {
        public List<FlowOSUser> Users { get; } = [];

        public Task<FlowOSUser?> FindByEmailAsync(string email, CancellationToken ct) =>
            Task.FromResult(Users.FirstOrDefault(u => string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase)));

        public Task<Guid?> FindPlatformOperatorIdAsync(string email, CancellationToken ct) =>
            Task.FromResult<Guid?>(operatorExists && email == "admin@flowos.local" ? OperatorId : null);

        public Task<string> HashPasswordAsync(FlowOSUser user, string password, CancellationToken ct) => Task.FromResult("hashed");

        public Task AddAsync(FlowOSUser user, CancellationToken ct)
        {
            Users.Add(user);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeAudit : IOperatorAuditRepository
    {
        public List<OperatorAuditEntry> Entries { get; } = [];
        public void Add(OperatorAuditEntry entry) => Entries.Add(entry);
        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> ExistsForSourceEventAsync(Guid sourceEventId, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<IReadOnlyList<OperatorAuditEntry>> ListAsync(OperatorAuditFilter filter, int skip, int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<OperatorAuditEntry>>([]);

        public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) => Task.FromResult(0);
    }

    private static (ServiceProvider Services, FakeStore Store, FakeAudit Audit) Build(bool operatorExists = true)
    {
        var store = new FakeStore(operatorExists);
        var audit = new FakeAudit();
        var services = new ServiceCollection()
            .AddSingleton<IReviewAccountStore>(store)
            .AddSingleton<IOperatorAuditRepository>(audit)
            .AddSingleton<OperatorAuditTrail>()
            .AddSingleton(TimeProvider.System)
            .AddScoped<ReviewAccountHandler>()
            .BuildServiceProvider();
        return (services, store, audit);
    }

    private static async Task<(int Code, string Out, string Err)> Run(ServiceProvider services, string password, params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var code = await ReviewAccountCommand.RunAsync(services, args, new StringReader(password + "\n"), output, error);
        return (code, output.ToString(), error.ToString());
    }

    private static string[] Create(string email = "reviewer@example.com", string op = "admin@flowos.local") =>
        ["review-account", "create", "--email", email, "--operator", op, "--reason", "Meta App Review"];

    [Fact]
    public void OnlyTheReviewAccountVerb_IsHandled()
    {
        Assert.True(ReviewAccountCommand.Handles(["review-account", "create"]));
        Assert.False(ReviewAccountCommand.Handles(["--urls", "http://+:8080"]));
        Assert.False(ReviewAccountCommand.Handles([]));
    }

    [Fact]
    public async Task Create_ReadsThePasswordFromStdin_MakesTheAccount_AndNeverPrintsThePassword()
    {
        var (services, store, audit) = Build();
        await using var _ = services;

        var (code, output, error) = await Run(services, Password, Create());

        Assert.Equal(0, code);
        var user = Assert.Single(store.Users);
        Assert.True(user.IsReviewAccount);
        Assert.Contains(user.Id.ToString(), output);
        Assert.DoesNotContain(Password, output);
        Assert.DoesNotContain(Password, error);
        Assert.Equal(OperatorId, Assert.Single(audit.Entries).ActorId.Value);
    }

    [Fact]
    public async Task AMissingOption_IsAUsageError_WithExitCodeTwo_AndNothingIsDone()
    {
        var (services, store, _) = Build();
        await using var _ = services;

        var (code, _, error) = await Run(services, Password, "review-account", "create", "--email", "reviewer@example.com");

        Assert.Equal(2, code);
        Assert.Contains("usage:", error);
        Assert.Empty(store.Users);
    }

    [Fact]
    public async Task AnOperatorWhoIsNotAPlatformAdmin_IsRefused_AndNothingIsDone()
    {
        var (services, store, audit) = Build(operatorExists: false);
        await using var _ = services;

        var (code, _, error) = await Run(services, Password, Create());

        Assert.Equal(1, code);
        Assert.Contains("user.review_account_operator_not_platform_admin", error);
        Assert.Empty(store.Users);
        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task ADomainRefusal_IsAnErrorKeyAndExitCodeOne_NotAStackTrace()
    {
        var (services, _, _) = Build();
        await using var _ = services;
        await Run(services, Password, Create());

        var (code, _, error) = await Run(services, Password, Create());

        Assert.Equal(1, code);
        Assert.Equal("error: user.review_account_email_taken", error.Trim());
    }

    [Fact]
    public async Task Revoke_EndsTheAccountsExemption()
    {
        var (services, store, _) = Build();
        await using var _ = services;
        await Run(services, Password, Create());

        var (code, output, _) = await Run(services, "", "review-account", "revoke", "--email", "reviewer@example.com", "--operator", "admin@flowos.local", "--reason", "review finished");

        Assert.Equal(0, code);
        Assert.Contains("revoked", output);
        Assert.False(Assert.Single(store.Users).IsReviewAccount);
    }
}
