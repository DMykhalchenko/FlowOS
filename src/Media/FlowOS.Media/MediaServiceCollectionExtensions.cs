using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FlowOS.Media;

/// <summary>
/// Composition-root wiring for the Media capability. Registers the upload pipeline plus the
/// dev/interim <see cref="FilesystemMediaStore"/>. Swapping to the durable R2 adapter is a
/// one-line change here (ADR-0011) — register a different <see cref="IMediaStore"/>.
/// </summary>
public static class MediaServiceCollectionExtensions
{
    public static IServiceCollection AddMediaCapability(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<MediaUploadPolicy>(configuration.GetSection("Media:Upload"));
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<MediaUploadPolicy>>().Value);

        services.AddSingleton<IMediaVariantGenerator, PassthroughMediaVariantGenerator>();
        services.AddScoped<MediaUploadService>();

        services.Configure<FilesystemMediaStoreOptions>(configuration.GetSection("Media:Filesystem"));
        services.AddSingleton<IMediaStore, FilesystemMediaStore>();

        return services;
    }
}
