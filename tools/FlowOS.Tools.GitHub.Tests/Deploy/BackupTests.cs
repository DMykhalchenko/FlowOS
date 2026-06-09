using FlowOS.Tools.GitHub.Deploy;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Deploy;

public class BackupTests
{
    private static readonly DateTimeOffset Ts = new(2026, 6, 9, 3, 5, 7, TimeSpan.Zero);

    [Fact]
    public void R2Settings_AllPresent_IsCreated()
    {
        var s = R2Settings.TryCreate("acct", "key", "secret", "bucket");
        Assert.NotNull(s);
        Assert.Equal("https://acct.r2.cloudflarestorage.com", s!.ServiceUrl);
    }

    [Theory]
    [InlineData(null, "k", "s", "b")]
    [InlineData("a", "", "s", "b")]
    [InlineData("a", "k", "  ", "b")]
    [InlineData("a", "k", "s", null)]
    public void R2Settings_AnyMissing_IsNull(string? account, string? key, string? secret, string? bucket)
        => Assert.Null(R2Settings.TryCreate(account, key, secret, bucket));

    [Fact]
    public void BackupNaming_KeyIsPrefixedAndTimestamped()
    {
        Assert.Equal("backups/production/", BackupNaming.Prefix("production"));
        Assert.Equal("backups/production/production-20260609-030507-9f3a1c.sql",
            BackupNaming.Key("production", Ts, "9f3a1c"));
        Assert.Equal("staging-20260609-030507-abc.sql",
            BackupNaming.LocalFileName("staging", Ts, "abc"));
    }

    [Fact]
    public void BackupRetention_KeepsNewestNAndDeletesRest()
    {
        var keys = new[]
        {
            "backups/prod/prod-20260601-000000-a.sql",
            "backups/prod/prod-20260603-000000-b.sql",
            "backups/prod/prod-20260602-000000-c.sql",
            "backups/prod/prod-20260605-000000-d.sql",
        };

        var toDelete = BackupRetention.SelectForDeletion(keys, keep: 2);

        // Newest two (06-05, 06-03) kept; oldest two (06-02, 06-01) deleted.
        Assert.Equal(2, toDelete.Count);
        Assert.Contains("backups/prod/prod-20260601-000000-a.sql", toDelete);
        Assert.Contains("backups/prod/prod-20260602-000000-c.sql", toDelete);
    }

    [Fact]
    public void BackupRetention_KeepZero_DeletesAll()
        => Assert.Equal(2, BackupRetention.SelectForDeletion(new[] { "a.sql", "b.sql" }, 0).Count);

    [Fact]
    public void BackupRetention_IgnoresNonSqlObjects()
    {
        var toDelete = BackupRetention.SelectForDeletion(new[] { "x.sql", "notes.txt", "y.sql", "z.sql" }, keep: 1);
        Assert.DoesNotContain("notes.txt", toDelete);
        Assert.Equal(2, toDelete.Count);
    }

    [Fact]
    public void BackupOperation_DryRun_NoExecutionReportsR2State()
    {
        var target = DeployTarget.Resolve("staging")!;
        var op = new BackupOperation(() => null); // R2 not configured

        var result = op.Run(target, "/tmp/b", "abc123", keep: 14, dryRun: true, Ts);

        Assert.True(result.IsSuccess);
        Assert.False(result.Value!.Executed);
        Assert.False(result.Value.R2Configured);
        Assert.Null(result.Value.R2Key);
        Assert.EndsWith("staging-20260609-030507-abc123.sql", result.Value.LocalPath);
    }

    [Fact]
    public void BackupOperation_DryRun_WithR2_ReportsConfiguredKey()
    {
        var target = DeployTarget.Resolve("production")!;
        var op = new BackupOperation(() => new R2Settings("acct", "k", "s", "bucket"));

        var result = op.Run(target, "/tmp/b", "abc123", keep: 14, dryRun: true, Ts);

        Assert.True(result.Value!.R2Configured);
        Assert.Equal("backups/production/production-20260609-030507-abc123.sql", result.Value.R2Key);
    }
}
