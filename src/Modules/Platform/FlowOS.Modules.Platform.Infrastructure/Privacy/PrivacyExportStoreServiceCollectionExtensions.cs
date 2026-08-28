// SPDX-License-Identifier: Apache-2.0
using Amazon.Runtime;
using Amazon.S3;
using FlowOS.Modules.Platform.Application.Privacy;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Platform.Infrastructure.Privacy;

/// <summary>
/// Composition-root wiring for the data-export store (#4617), selected by <c>Privacy:Export:Store</c> —
/// <c>r2</c> for the durable private bucket, the filesystem adapter otherwise.
/// </summary>
/// <remarks>
/// Its own extension rather than a private method inside <c>AddPlatformInfrastructure</c>, for the reason
/// <c>AddMediaCapability</c> is one: the selection has two fail-fast rules that are worth testing on their
/// own, and reaching them through the whole module's registration would mean standing up Identity and
/// OpenIddict to assert a configuration mistake.
/// </remarks>
public static class PrivacyExportStoreServiceCollectionExtensions
{
    public static IServiceCollection AddPrivacyExportStore(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection("Privacy:Export:R2");

        if (!string.Equals(configuration["Privacy:Export:Store"], "r2", StringComparison.OrdinalIgnoreCase))
        {
            // Configured credentials with no selector is a deployment that BELIEVES it is on R2 and is not.
            // It fails in the one direction nothing reports: every dossier is written to the container's own
            // filesystem — which no volume backs (measured on staging, where the only mounts are
            // /var/flowos/media and /var/flowos/dp-keys) — so it is gone on the next recreate while the
            // person's link stays live for the rest of its seven days, pointing at nothing. The mirror of
            // the check below, and the more likely mistake of the two: forgetting one line is easier than
            // filling in four.
            if (section.GetChildren().Any(c => !string.IsNullOrWhiteSpace(c.Value)))
                throw new InvalidOperationException("privacy.export_r2_credentials_without_selector");

            services.Configure<FilesystemPrivacyExportStoreOptions>(configuration.GetSection("Privacy:Export:Filesystem"));
            services.AddSingleton<IPrivacyExportStore, FilesystemPrivacyExportStore>();
            return services;
        }

        // Fail fast at startup on an incomplete r2 selection rather than on the first export — which is a
        // legal deadline, not a page view, and would fail hours after the misconfiguration was deployed.
        var configured = section.Get<R2PrivacyExportStoreOptions>() ?? new R2PrivacyExportStoreOptions();
        if (string.IsNullOrWhiteSpace(configured.ServiceUrl)
            || string.IsNullOrWhiteSpace(configured.BucketName)
            || string.IsNullOrWhiteSpace(configured.AccessKeyId)
            || string.IsNullOrWhiteSpace(configured.SecretAccessKey))
            throw new InvalidOperationException("privacy.export_r2_configuration_required");

        services.Configure<R2PrivacyExportStoreOptions>(section);
        services.AddSingleton<IPrivacyExportStore>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<R2PrivacyExportStoreOptions>>();
            var o = options.Value;
            var config = new AmazonS3Config
            {
                ServiceURL = o.ServiceUrl,
                ForcePathStyle = true,
                // #2751 — the SDK's WHEN_SUPPORTED default streams PutObject with a trailing checksum,
                // which R2 does not implement; every upload 500'd. WHEN_REQUIRED only sends one when the
                // caller opts in, which this adapter never does.
                RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
            };

            // The client is built HERE rather than resolved from the container: the media capability
            // registers its own IAmazonS3 against its own bucket and credentials, and resolving that one
            // would quietly write every personal dossier into the avatar bucket.
            var client = new AmazonS3Client(
                new BasicAWSCredentials(o.AccessKeyId, o.SecretAccessKey), config);

            return new R2PrivacyExportStore(client, options);
        });

        return services;
    }
}
