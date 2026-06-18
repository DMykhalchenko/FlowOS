using Amazon.Runtime;
using Amazon.S3;
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.Media;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Media;

/// <summary>
/// Live smoke test against the private <c>flowos-media</c> R2 bucket — put / get / delete.
/// Requires real credentials in environment variables; skipped automatically when absent.
/// Run on the target environment after deploying with <c>Media__Store=r2</c>:
///
///   dotnet test ... --filter "Category=RequiresR2"
///
/// Required env vars: <c>Media__R2__ServiceUrl</c>, <c>Media__R2__BucketName</c>,
/// <c>Media__R2__AccessKeyId</c>, <c>Media__R2__SecretAccessKey</c>.
/// </summary>
[Trait("Category", "RequiresR2")]
public sealed class R2MediaStoreSmokeTests
{
    private static readonly string? ServiceUrl = Environment.GetEnvironmentVariable("Media__R2__ServiceUrl");
    private static readonly string? BucketName = Environment.GetEnvironmentVariable("Media__R2__BucketName");
    private static readonly string? AccessKeyId = Environment.GetEnvironmentVariable("Media__R2__AccessKeyId");
    private static readonly string? SecretAccessKey = Environment.GetEnvironmentVariable("Media__R2__SecretAccessKey");

    private static bool CredentialsPresent =>
        !string.IsNullOrWhiteSpace(ServiceUrl)
        && !string.IsNullOrWhiteSpace(BucketName)
        && !string.IsNullOrWhiteSpace(AccessKeyId)
        && !string.IsNullOrWhiteSpace(SecretAccessKey);

    private static (R2MediaStore store, IAmazonS3 client) Build()
    {
        var options = new R2MediaStoreOptions
        {
            ServiceUrl = ServiceUrl!,
            BucketName = BucketName!,
            AccessKeyId = AccessKeyId!,
            SecretAccessKey = SecretAccessKey!,
        };
        var awsConfig = new AmazonS3Config { ServiceURL = options.ServiceUrl, ForcePathStyle = true };
        var client = new AmazonS3Client(new BasicAWSCredentials(options.AccessKeyId, options.SecretAccessKey), awsConfig);
        var store = new R2MediaStore(client, Options.Create(options));
        return (store, client);
    }

    [SkippableFact]
    public async Task PutGetDelete_RoundTripsAgainstRealBucket()
    {
        Skip.IfNot(CredentialsPresent, "R2 credentials not present — set Media__R2__* env vars to run this test.");

        var (store, client) = Build();

        // Use a smoke-test-specific scope so the key cannot collide with real media refs.
        var reference = MediaRef.From($"smoke.{Guid.NewGuid():N}.{Guid.NewGuid():N}");
        var content = new MediaContent("flowos-r2-smoke"u8.ToArray(), "text/plain");

        try
        {
            // Put
            await store.PutAsync(reference, MediaVariant.Original, content);

            // Get — bytes and content type must round-trip
            var retrieved = await store.GetAsync(reference, MediaVariant.Original);
            Assert.NotNull(retrieved);
            Assert.Equal(content.ContentType, retrieved!.ContentType);
            Assert.Equal(content.Bytes, retrieved.Bytes);

            // Missing variant returns null (not an exception)
            Assert.Null(await store.GetAsync(reference, MediaVariant.Thumbnail));
        }
        finally
        {
            // Delete — cleans up; idempotent even on partial put failure
            await store.DeleteAsync(reference);
            client.Dispose();
        }

        // Confirm object is gone after delete
        var (store2, client2) = Build();
        try
        {
            Assert.Null(await store2.GetAsync(reference, MediaVariant.Original));
        }
        finally
        {
            client2.Dispose();
        }
    }
}
