// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.ClassCatalogue;

namespace FlowOS.Web.Help;

/// <summary>The help of a host with no articles of its own (#14041): empty until the library was read, and from then on the same as the site's. Who asks later than <see cref="Fresh"/> after the last read reads it again, over the articles already here; a failed read is tried again by whoever asks next.</summary>
public sealed class ReadHelpCatalogue(IHelpLibraryClient client, string site, TimeProvider clock) : IHelpCatalogue, IHelpShotCatalogue, IClassCatalogueLinks
{
    /// <summary>A phone keeps an app alive for days, and an article is corrected on the site meanwhile (#14058).</summary>
    public static readonly TimeSpan Fresh = TimeSpan.FromHours(6);

    private sealed record Shelf(HelpArticleIndex Index, IReadOnlyDictionary<(string Slug, int Step), IReadOnlyList<HelpShot>> Shots, bool ClassCatalogue, DateTimeOffset ReadAt);

    private static readonly Shelf s_empty = new(new([]), new Dictionary<(string, int), IReadOnlyList<HelpShot>>(), false, default);

    private readonly object _gate = new();
    private Task? _reading;
    private volatile Shelf _shelf = s_empty;

    public event Action? Changed;

    public bool IsRead => !ReferenceEquals(_shelf, s_empty);

    public IReadOnlyList<HelpArticle> All => _shelf.Index.All;

    public IReadOnlyList<string> Failed => [];

    public string? Window => null;

    public string Root => site + "/help/shots/";

    /// <summary>Those who ask at once share one read, so none of them may cancel it for the others.</summary>
    public Task ReadAsync()
    {
        lock (_gate)
        {
            // A clock set back must not keep the old articles for longer.
            if ((clock.GetUtcNow() - _shelf.ReadAt).Duration() < Fresh)
                return Task.CompletedTask;

            return _reading is { IsCompleted: false } reading ? reading : _reading = ReadOnceAsync();
        }
    }

    private async Task ReadOnceAsync()
    {
        var library = await client.ReadAsync(CancellationToken.None).ConfigureAwait(false);
        _shelf = new(
            new([.. library.Articles.Select(a => new HelpArticle(
                a.Slug, a.Title, string.Empty, a.Role, a.Section, a.Route, a.Minutes, a.Updated, a.Related,
                [.. a.Steps.Select(s => new HelpStep(s.Number, s.Title, s.Text, string.Empty, s.Route))], a.IntroMarkdown))]),
            library.Articles
                .SelectMany(a => a.Steps.Select(s => (Key: (a.Slug, s.Number), Shots: (IReadOnlyList<HelpShot>)[.. s.Shots.Select(p => new HelpShot(a.Slug, s.Number, p.Width, p.Theme, p.File, p.ImageWidth, p.ImageHeight, p.Marker))])))
                .ToDictionary(x => x.Key, x => x.Shots),
            library.ClassCatalogue,
            clock.GetUtcNow());
        Changed?.Invoke();
    }

    public Task VoteAsync(string slug, bool helpful) => client.VoteAsync(slug, helpful, CancellationToken.None);

    public HelpArticle? Find(string slug) => All.FirstOrDefault(a => a.Slug == slug);

    public IReadOnlyList<HelpArticle> OfRole(HelpRole role) => _shelf.Index.OfRole(role);

    public HelpArticle? ForRoute(string path) => _shelf.Index.ForRoute(path);

    public IReadOnlyList<HelpArticle> Search(string query) => _shelf.Index.Search(query);

    public IReadOnlyList<HelpShot> For(string slug, int step) => _shelf.Shots.GetValueOrDefault((slug, step)) ?? [];

    // Of the links into the catalogue the help asks this one question; the pages that ask the others bring the answer with what they read.
    public Task<bool> CatalogueExistsAsync(CancellationToken cancellationToken) => Task.FromResult(_shelf.ClassCatalogue);

    public Task<ClassCatalogueLink?> ForSpaceAsync(string spaceSlug, CancellationToken cancellationToken) => Task.FromResult<ClassCatalogueLink?>(null);

    public Task<ClassCatalogueLink?> GuideForSpaceAsync(string spaceSlug, CancellationToken cancellationToken) => Task.FromResult<ClassCatalogueLink?>(null);

    public Task<ClassCatalogueLink?> ForTeacherAsync(string teacherSlug, CancellationToken cancellationToken) => Task.FromResult<ClassCatalogueLink?>(null);

    public Task<ClassCatalogueLink?> ForDirectionAsync(string directionKey, CancellationToken cancellationToken) => Task.FromResult<ClassCatalogueLink?>(null);

    public Task<string?> CityPathAsync(string city, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
}
