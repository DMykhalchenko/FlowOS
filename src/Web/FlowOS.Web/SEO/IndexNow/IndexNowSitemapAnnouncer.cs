// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.SearchEngines;
using FlowOS.Modules.Platform.Domain.SearchEngines;
using FlowOS.Web.Localization;

namespace FlowOS.Web.SEO.IndexNow;

/// <summary>Announces what is new or changed in the sitemap since the last accepted announcement (#13859).</summary>
/// <remarks>
/// An address is announced when it first appears in the sitemap and again when its <c>lastmod</c> moves (at most once a day, <see cref="SearchAnnouncement.IsDue"/>). A page with no <c>lastmod</c>
/// carries no sign of a change, so it is announced once. An address that left the sitemap is forgotten, so it is announced again if it comes back.
/// </remarks>
internal sealed class IndexNowSitemapAnnouncer
{
    // The protocol takes 10 000 addresses in one request; a smaller batch keeps one refusal from holding back the rest.
    internal const int BatchSize = 200;

    private readonly ISearchAnnouncementStore _store;
    private readonly IIndexNowSubmitter _submitter;
    private readonly TimeProvider _timeProvider;

    public IndexNowSitemapAnnouncer(ISearchAnnouncementStore store, IIndexNowSubmitter submitter, TimeProvider timeProvider)
    {
        _store = store;
        _submitter = submitter;
        _timeProvider = timeProvider;
    }

    /// <summary>The number of sitemap entries announced.</summary>
    public async Task<int> AnnounceAsync(IReadOnlyList<SitemapEntry> entries, CancellationToken ct)
    {
        var now = _timeProvider.GetUtcNow();
        var advertised = entries.DistinctBy(e => e.Path, StringComparer.Ordinal).ToList();
        var known = (await _store.GetAllAsync(ct).ConfigureAwait(false)).ToDictionary(a => a.Path, StringComparer.Ordinal);

        foreach (var gone in known.Keys.Except(advertised.Select(e => e.Path), StringComparer.Ordinal))
            _store.Remove(known[gone]);

        await _store.SaveChangesAsync(ct).ConfigureAwait(false);

        var announced = 0;
        foreach (var batch in advertised.Where(e => !known.TryGetValue(e.Path, out var row) || row.IsDue(e.LastModified, now)).Chunk(BatchSize))
        {
            // Recorded only after the API accepted: a refused batch stays due and goes out on a later sweep.
            if (!await _submitter.SubmitManyAsync([.. batch.SelectMany(AddressesOf)], ct).ConfigureAwait(false))
                continue;

            foreach (var entry in batch)
            {
                if (known.TryGetValue(entry.Path, out var row))
                    row.RecordAgain(entry.LastModified, now);
                else
                    _store.Add(SearchAnnouncement.Record(entry.Path, entry.LastModified, now));
            }

            await _store.SaveChangesAsync(ct).ConfigureAwait(false);
            announced += batch.Length;
        }

        return announced;
    }

    // A page with an English version is two addresses, as in the sitemap (SitemapGenerator).
    private static IEnumerable<string> AddressesOf(SitemapEntry entry) =>
        PublicLanguage.HasEnglish(entry.Path)
            ? [entry.Path, PublicLanguage.PathIn(entry.Path, PublicLanguage.English)]
            : [entry.Path];
}
