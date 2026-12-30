// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.SEO.IndexNow;

/// <summary>
/// The clock around <see cref="IndexNowSitemapAnnouncer"/> (#13859). A sweep and not an event handler: a guide or a help article changes with a deploy, and a catalogue page or a storefront becomes
/// indexable as classes come and go, so none of them has an event to react to.
/// </summary>
internal sealed class IndexNowSitemapWorker : PeriodicWorker
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptions<IndexNowOptions> _options;
    private readonly ILogger<IndexNowSitemapWorker> _logger;

    public IndexNowSitemapWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        IOptions<IndexNowOptions> options,
        ILogger<IndexNowSitemapWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _options = options;
        _logger = logger;
    }

    // Not at start: the engine answers a submission by fetching the key file, which this host does not serve until it has started.
    protected override bool RunOnStart => false;

    protected override Task ExecuteTickAsync(CancellationToken cancellationToken) => SweepAsync(cancellationToken);

    internal async Task SweepAsync(CancellationToken cancellationToken)
    {
        if (!_options.Value.IsConfigured)
            return;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var entries = await SitemapEndpoints.CollectAsync(scope.ServiceProvider, cancellationToken).ConfigureAwait(false);
        var announced = await scope.ServiceProvider.GetRequiredService<IndexNowSitemapAnnouncer>()
            .AnnounceAsync(entries, cancellationToken)
            .ConfigureAwait(false);

        if (announced > 0)
            _logger.LogInformation("IndexNow: announced {Count} of {Total} sitemap addresses this sweep.", announced, entries.Count);
    }
}
