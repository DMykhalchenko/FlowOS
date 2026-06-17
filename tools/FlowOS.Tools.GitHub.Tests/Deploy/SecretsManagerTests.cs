using FlowOS.Tools.GitHub.Deploy;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Deploy;

public sealed class SecretsManagerTests
{
    private static readonly DeployTarget Staging = DeployTarget.Resolve("staging")!;

    [Fact]
    public void ParseDotenv_ParsesKeyValue_IgnoresCommentsAndBlanks()
    {
        var map = SecretsManager.ParseDotenv("""
            # a comment
            POSTGRES_PASSWORD=s3cret

            Media__Store=r2
            """);

        Assert.Equal(2, map.Count);
        Assert.Equal("s3cret", map["POSTGRES_PASSWORD"]);
        Assert.Equal("r2", map["Media__Store"]);
    }

    [Fact]
    public void ParseDotenv_StripsSurroundingQuotes_AndKeepsInnerEquals()
    {
        var map = SecretsManager.ParseDotenv("""
            Media__R2__ServiceUrl="https://acc.r2.cloudflarestorage.com"
            Auth__Jwt__SigningKey='a=b=c'
            export R2_ACCOUNT_ID=abc123
            """);

        Assert.Equal("https://acc.r2.cloudflarestorage.com", map["Media__R2__ServiceUrl"]);
        Assert.Equal("a=b=c", map["Auth__Jwt__SigningKey"]);
        Assert.Equal("abc123", map["R2_ACCOUNT_ID"]);
    }

    [Fact]
    public void Decrypt_AbsentFile_ReturnsEmptySuccess()
    {
        var manager = new SecretsManager(_ => false, _ => (0, ""));

        var result = manager.Decrypt(Staging);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    [Fact]
    public void Decrypt_SopsFailure_ReturnsFailure()
    {
        var manager = new SecretsManager(_ => true, _ => (1, ""));

        var result = manager.Decrypt(Staging);

        Assert.True(result.IsFailure);
        Assert.Contains(result.Errors, e => e.Contains("secrets_decrypt_failed", StringComparison.Ordinal));
    }

    [Fact]
    public void Decrypt_Success_ParsesDecryptedOutput()
    {
        var manager = new SecretsManager(_ => true, path =>
        {
            Assert.Equal(Path.Combine("secrets", "staging.sops.env"), path);
            return (0, "Media__R2__BucketName=flowos-media\nPOSTGRES_PASSWORD=p");
        });

        var result = manager.Decrypt(Staging);

        Assert.True(result.IsSuccess);
        Assert.Equal("flowos-media", result.Value!["Media__R2__BucketName"]);
        Assert.Equal("p", result.Value!["POSTGRES_PASSWORD"]);
    }

    [Fact]
    public void SecretsFile_IsPerEnvironment()
    {
        Assert.Equal(Path.Combine("secrets", "staging.sops.env"), SecretsManager.SecretsFile(Staging));
        Assert.Equal(Path.Combine("secrets", "production.sops.env"), SecretsManager.SecretsFile(DeployTarget.Resolve("production")!));
    }
}
