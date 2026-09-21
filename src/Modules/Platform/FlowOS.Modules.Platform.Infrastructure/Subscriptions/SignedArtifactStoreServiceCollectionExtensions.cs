// SPDX-License-Identifier: Apache-2.0
using Amazon.Runtime;
using Amazon.S3;
using FlowOS.Modules.Platform.Application.Subscriptions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Platform.Infrastructure.Subscriptions;

/// <summary>
/// Composition-root wiring for the signed-artefact store (#5363), selected by <c>Signing:Artifacts:Store</c>
/// — <c>r2</c> for the durable private bucket, the filesystem adapter otherwise. Same two fail-fast rules as
/// <c>AddPrivacyExportStore</c>, for the same reason: the failure they prevent is silent and late.
/// </summary>
public static class SignedArtifactStoreServiceCollectionExtensions
{
    public static IServiceCollection AddSignedArtifactStore(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection("Signing:Artifacts:R2");

        if (!string.Equals(configuration["Signing:Artifacts:Store"], "r2", StringComparison.OrdinalIgnoreCase))
        {
            // Credentials with no selector is a deployment that BELIEVES it is on R2 and is not. Nothing
            // mounts a volume at the filesystem adapter's root, so the artefact is lost on the next
            // recreate while SignatureProof.ArtifactStorageRef still says it exists.
            if (section.GetChildren().Any(c => !string.IsNullOrWhiteSpace(c.Value)))
                throw new InvalidOperationException("platform.signing.artifact_r2_credentials_without_selector");

            services.Configure<FilesystemSignedArtifactStoreOptions>(configuration.GetSection("Signing:Artifacts:Filesystem"));
            services.AddSingleton<ISignedArtifactStore, FilesystemSignedArtifactStore>();
            return services;
        }

        var configured = section.Get<R2SignedArtifactStoreOptions>() ?? new R2SignedArtifactStoreOptions();
        if (string.IsNullOrWhiteSpace(configured.ServiceUrl)
            || string.IsNullOrWhiteSpace(configured.BucketName)
            || string.IsNullOrWhiteSpace(configured.AccessKeyId)
            || string.IsNullOrWhiteSpace(configured.SecretAccessKey))
            throw new InvalidOperationException("platform.signing.artifact_r2_configuration_required");

        services.Configure<R2SignedArtifactStoreOptions>(section);
        services.AddSingleton<ISignedArtifactStore>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<R2SignedArtifactStoreOptions>>();
            var o = options.Value;
            var config = new AmazonS3Config
            {
                ServiceURL = o.ServiceUrl,
                ForcePathStyle = true,
                // #2751 — the SDK's WHEN_SUPPORTED default streams PutObject with a trailing checksum,
                // which R2 does not implement.
                RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
            };

            // Built here, not resolved from the container: media and privacy-export each register their own
            // client against their own bucket, and resolving one would write legal evidence into it.
            var client = new AmazonS3Client(new BasicAWSCredentials(o.AccessKeyId, o.SecretAccessKey), config);

            return new R2SignedArtifactStore(client, options);
        });

        return services;
    }
}
