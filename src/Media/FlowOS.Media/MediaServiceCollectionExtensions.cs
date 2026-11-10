// SPDX-License-Identifier: Apache-2.0
using Amazon.Runtime;
using Amazon.S3;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FlowOS.Media;

/// <summary>
/// Composition-root wiring for the Media capability. Registers the upload pipeline and selects the
/// storage adapter by <c>Media:Store</c> (<c>filesystem</c> dev/interim default, or <c>r2</c> for
/// the durable private R2 bucket). Switching adapters is a one-line config change (ADR-0011) — the
/// rest of the system depends only on <see cref="IMediaStore"/>.
/// </summary>
public static class MediaServiceCollectionExtensions
{
    public static IServiceCollection AddMediaCapability(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<MediaUploadPolicy>(configuration.GetSection("Media:Upload"));
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<MediaUploadPolicy>>().Value);

        services.AddSingleton<IMediaVariantGenerator, SkiaMediaVariantGenerator>();
        services.AddScoped<MediaVariantResolver>();
        services.AddScoped<MediaUploadService>();

        if (string.Equals(configuration["Media:Store"], "r2", StringComparison.OrdinalIgnoreCase))
            AddR2Store(services, configuration);
        else
            AddFilesystemStore(services, configuration);

        return services;
    }

    private static void AddFilesystemStore(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<FilesystemMediaStoreOptions>(configuration.GetSection("Media:Filesystem"));
        services.AddSingleton<IMediaStore, FilesystemMediaStore>();
    }

    private static void AddR2Store(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection("Media:R2");

        // Fail fast at startup on an incomplete r2 selection, rather than a cryptic auth error on
        // the first media request. Credentials still come from the environment, never the repo.
        var options = section.Get<R2MediaStoreOptions>() ?? new R2MediaStoreOptions();
        if (string.IsNullOrWhiteSpace(options.ServiceUrl)
            || string.IsNullOrWhiteSpace(options.BucketName)
            || string.IsNullOrWhiteSpace(options.AccessKeyId)
            || string.IsNullOrWhiteSpace(options.SecretAccessKey))
            throw new InvalidOperationException("media.r2_configuration_required");

        services.Configure<R2MediaStoreOptions>(section);
        services.AddSingleton<IAmazonS3>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<R2MediaStoreOptions>>().Value;
            var config = new AmazonS3Config
            {
                ServiceURL = options.ServiceUrl,
                ForcePathStyle = true,
                // #2751 — the SDK's WHEN_SUPPORTED default streams PutObject with a trailing
                // checksum (STREAMING-AWS4-HMAC-SHA256-PAYLOAD-TRAILER signing), which R2 does not
                // implement; every upload 500'd. WHEN_REQUIRED only sends a checksum when the
                // caller explicitly opts in via ChecksumAlgorithm, which R2MediaStore never does.
                RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
            };
            return new AmazonS3Client(new BasicAWSCredentials(options.AccessKeyId, options.SecretAccessKey), config);
        });
        services.AddSingleton<IMediaStore, R2MediaStore>();
    }
}
