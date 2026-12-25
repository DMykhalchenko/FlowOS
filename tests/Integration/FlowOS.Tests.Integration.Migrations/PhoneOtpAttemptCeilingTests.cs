using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #8829 / ADR-0029 — the attempt ceiling of an SMS code counts every guess that is EVALUATED. Before the row version, Verify did
// AttemptCount++ on an in-memory copy and saved with nothing between, so N parallel requests each loaded the same count, each added one
// and the last write won: 20 parallel wrong guesses against a ceiling of 5 were all compared against the code (measured: 20/20, 19/20,
// 20/20, stored count 4-5). Real server on purpose: the check is Postgres's xmin.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class PhoneOtpAttemptCeilingTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string Number = "+380501234567";
    private static readonly DateTimeOffset At = new(2026, 10, 27, 12, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_otp_ceiling_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new PlatformDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PlatformDbContext> Options() =>
        new DbContextOptionsBuilder<PlatformDbContext>().UseNpgsql(_connectionString).Options;

    private sealed class FixedTime(DateTimeOffset at) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => at;
    }

    private sealed class NoAccountToConfirm : IAccountPhoneConfirmation
    {
        public Task<bool> ConfirmAsync(AccountPhoneKey phone, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private async Task IssueAsync()
    {
        Assert.True(AccountPhoneKey.TryCreate(Number, out var phone));
        await using var ctx = new PlatformDbContext(Options());
        ctx.PhoneVerificationCodes.Add(PhoneVerificationCode.Issue(phone, PhoneOtpPurpose.PhoneOwnership, "123456", At));
        await ctx.SaveChangesAsync();
    }

    private async Task<string> RedeemAsync(string guess)
    {
        await using var ctx = new PlatformDbContext(Options());
        var handler = new VerifyPhoneVerificationCodeHandler(
            new PhoneVerificationCodeRepository(ctx), new NoAccountToConfirm(), new FixedTime(At));
        try
        {
            await handler.HandleAsync(new VerifyPhoneVerificationCodeCommand(Number, guess), CancellationToken.None);
            return "accepted";
        }
        catch (InvalidOperationException ex)
        {
            return ex.Message;
        }
    }

    [Fact]
    public async Task ParallelWrongGuesses_AreEvaluatedNoMoreThanTheCeiling()
    {
        await IssueAsync();

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 20).Select(i => RedeemAsync($"00000{i % 10}")));

        Assert.True(
            outcomes.Count(o => o == "auth.phone_otp_incorrect") <= PhoneVerificationCode.MaxAttempts,
            "more guesses were compared against the code than the ceiling allows: " + string.Join(", ", outcomes));
        Assert.DoesNotContain("accepted", outcomes);

        await using var check = new PlatformDbContext(Options());
        var stored = await check.PhoneVerificationCodes.AsNoTracking().SingleAsync();
        Assert.True(stored.AttemptCount <= PhoneVerificationCode.MaxAttempts);
        Assert.Equal(outcomes.Count(o => o == "auth.phone_otp_incorrect"), stored.AttemptCount);
    }

    [Fact]
    public async Task ParallelSubmissionsOfTheCorrectCode_AcceptItOnce()
    {
        await IssueAsync();

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => RedeemAsync("123456")));

        Assert.Single(outcomes, o => o == "accepted");
        Assert.All(outcomes.Where(o => o != "accepted"), o => Assert.Contains(o, new[] { "auth.phone_otp_already_used", PhoneOtpConflict.Code }));
    }

    [Fact]
    public async Task SequentialWrongGuesses_StillStopAtTheCeiling()
    {
        await IssueAsync();

        var outcomes = new List<string>();
        for (var i = 0; i < PhoneVerificationCode.MaxAttempts + 2; i++)
            outcomes.Add(await RedeemAsync("000000"));

        Assert.Equal(PhoneVerificationCode.MaxAttempts, outcomes.Count(o => o == "auth.phone_otp_incorrect"));
        Assert.Equal(2, outcomes.Count(o => o == "auth.phone_otp_attempts_exceeded"));
    }
}
