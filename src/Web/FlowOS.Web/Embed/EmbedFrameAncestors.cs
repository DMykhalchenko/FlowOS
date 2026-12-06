// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using Microsoft.Extensions.Caching.Memory;

namespace FlowOS.Web.Embed;

// ADR-0024 §3 — which origins may frame a studio's booking widget. An EMPTY answer means "nobody":
// the caller then sends the app-wide `frame-ancestors 'none'`, so every way this can fail to produce a
// list — the feature dark, an unknown slug, a studio off the Pro plan, no site declared, or the read
// itself throwing — fails CLOSED.
public interface IEmbedFrameAncestors
{
    Task<IReadOnlyList<string>> ForStudioAsync(string slug, CancellationToken cancellationToken);

    // The same decision with the studio's colour beside it — what the loader needs to draw the trigger.
    // Null exactly when ForStudioAsync is empty: a studio whose widget may be framed by nobody has no door.
    Task<EmbedStudio?> DescribeAsync(string slug, CancellationToken cancellationToken);
}

public sealed record EmbedStudio(IReadOnlyList<string> Origins, string ColourHex, string InkHex);

public sealed partial class EmbedFrameAncestors : IEmbedFrameAncestors, IDisposable
{
    // Short on purpose: a site a studio just removed must stop being allowed within moments, and the
    // lookup is three indexed reads. The cache exists so a burst of opens does not become a burst of reads.
    internal static readonly TimeSpan CacheLifetime = TimeSpan.FromSeconds(30);

    private const int MaxSlugLength = 100;
    private const int MaxCachedStudios = 2000;
    private const string DevAncestorsKey = "BookingWidget:DevFrameAncestors";

    private readonly IServiceScopeFactory _scopeFactory;
    // Its OWN cache, bounded, rather than the application-wide IMemoryCache (GeoSuggestionCache's lesson,
    // #3537): the key space is whatever slugs strangers request, and an unbounded shared cache keyed by
    // caller-chosen strings is a memory lever handed to anyone.
    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = MaxCachedStudios });
    private readonly IReleaseFlagGate _flags;
    private readonly IReadOnlyList<string> _devAncestors;
    private readonly ILogger<EmbedFrameAncestors> _logger;

    public EmbedFrameAncestors(
        IServiceScopeFactory scopeFactory,
        IReleaseFlagGate flags,
        IHostEnvironment environment,
        IConfiguration configuration,
        ILogger<EmbedFrameAncestors> logger)
    {
        _scopeFactory = scopeFactory;
        _flags = flags;
        _logger = logger;

        // A studio's own sites are https-only (WidgetOrigin). A developer's stand page is plain http on a
        // loopback name, which that grammar rightly refuses — so Development alone may add origins from
        // configuration, each held to the same header-safe shape. Ignored in every other environment.
        _devAncestors = environment.IsDevelopment()
            ? [.. (configuration.GetSection(DevAncestorsKey).Get<string[]>() ?? []).Where(o => HeaderSafeOrigin().IsMatch(o))]
            : [];
    }

    public async Task<IReadOnlyList<string>> ForStudioAsync(string slug, CancellationToken cancellationToken) =>
        (await DescribeAsync(slug, cancellationToken).ConfigureAwait(false))?.Origins ?? [];

    public async Task<EmbedStudio?> DescribeAsync(string slug, CancellationToken cancellationToken)
    {
        if (!_flags.IsEnabled(ReleaseFlags.BookingEmbedWidget)
            || string.IsNullOrWhiteSpace(slug) || slug.Length > MaxSlugLength)
            return null;

        // One normalised slug for BOTH the cache key and the lookup (a tenant's slug is stored lower-case).
        // Keyed lower but read raw, a request for /embed/s/SINTEZ would cache "nobody" under the real
        // studio's key, and anyone repeating it could keep that studio's widget dark.
        slug = slug.ToLowerInvariant();
        var key = $"embed-frame-ancestors:{slug}";
        // "Nobody" is cached too, as the Nobody sentinel: a miss and a cached refusal must stay distinguishable.
        if (_cache.TryGetValue(key, out EmbedStudio? cached) && cached is not null)
            return cached.Origins.Count == 0 ? null : cached;

        EmbedStudio ancestors;
        try
        {
            ancestors = await ReadAsync(slug, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Not cached: a transient failure must not keep a working widget dark for the cache lifetime.
            _logger.LogWarning(ex, "Booking widget frame-ancestors lookup failed; the frame is refused.");
            return null;
        }

        _cache.Set(key, ancestors, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = CacheLifetime, Size = 1 });
        return ancestors.Origins.Count == 0 ? null : ancestors;
    }

    private static readonly EmbedStudio Nobody = new([], string.Empty, string.Empty);

    private async Task<EmbedStudio> ReadAsync(string slug, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;

        var tenant = await services.GetRequiredService<ITenantRepository>()
            .FindBySlugAsync(slug, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
            return Nobody;

        // D52-X66 (#12216): with the limits on the widget serves every studio, on every site it has declared; without them, a Pro one.
        if (!await services.GetRequiredService<FlowOS.Modules.Booking.Application.Quotas.WidgetSiteQuota>()
                .MayUseAsync(tenant.Id, cancellationToken).ConfigureAwait(false))
            return Nobody;

        var settings = await services.GetRequiredService<GetBookingWidgetSettingsQueryHandler>()
            .HandleAsync(new GetBookingWidgetSettingsQuery(tenant.Id), cancellationToken).ConfigureAwait(false);

        // The declared list decides: with no site declared the widget renders nowhere, and the developer
        // origins do not change that — they only join a list a studio has already opened.
        if (settings.Origins.Count == 0)
            return Nobody;

        // The loader's trigger and the frame's keys are one colour (D30-K2, #7516).
        var (colour, ink) = WidgetColours.For(settings.ColourHex, settings.InkHex, tenant.Accent);
        return new EmbedStudio([.. settings.Origins, .. _devAncestors], colour, ink);
    }

    public void Dispose() => _cache.Dispose();

    [GeneratedRegex("^https?://[a-z0-9.-]+(:[0-9]{1,5})?$")]
    private static partial Regex HeaderSafeOrigin();
}
