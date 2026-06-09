using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;

namespace FlowOS.Tools.GitHub.Deploy;

/// <summary>
/// Thin Cloudflare R2 client over the AWS S3 SDK (R2 is S3-compatible). Self-contained — no
/// external `aws`/`rclone` on the host. Used only when <see cref="R2Settings"/> is configured.
/// </summary>
public sealed class R2BackupClient : IDisposable
{
    private readonly IAmazonS3 _s3;
    private readonly string _bucket;

    public R2BackupClient(R2Settings settings)
    {
        var config = new AmazonS3Config
        {
            ServiceURL = settings.ServiceUrl,
            ForcePathStyle = true,
            AuthenticationRegion = "auto",
        };
        _s3 = new AmazonS3Client(new BasicAWSCredentials(settings.AccessKeyId, settings.SecretAccessKey), config);
        _bucket = settings.Bucket;
    }

    public Task UploadAsync(string localPath, string key, CancellationToken cancellationToken)
        => _s3.PutObjectAsync(
            new PutObjectRequest { BucketName = _bucket, Key = key, FilePath = localPath }, cancellationToken);

    public async Task<IReadOnlyList<string>> ListKeysAsync(string prefix, CancellationToken cancellationToken)
    {
        var keys = new List<string>();
        string? token = null;
        do
        {
            var response = await _s3.ListObjectsV2Async(
                new ListObjectsV2Request { BucketName = _bucket, Prefix = prefix, ContinuationToken = token },
                cancellationToken).ConfigureAwait(false);

            if (response.S3Objects is not null)
                keys.AddRange(response.S3Objects.Select(o => o.Key));

            token = response.IsTruncated == true ? response.NextContinuationToken : null;
        }
        while (token is not null);

        return keys;
    }

    public async Task DeleteAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken)
    {
        foreach (var key in keys)
            await _s3.DeleteObjectAsync(_bucket, key, cancellationToken).ConfigureAwait(false);
    }

    public void Dispose() => _s3.Dispose();
}
