// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.SearchEngines;
using FlowOS.Modules.Platform.Domain.SearchEngines;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.SearchEngines;

internal sealed class SearchAnnouncementStore : ISearchAnnouncementStore
{
    private readonly PlatformDbContext _db;

    public SearchAnnouncementStore(PlatformDbContext db) => _db = db;

    public async Task<IReadOnlyList<SearchAnnouncement>> GetAllAsync(CancellationToken cancellationToken) =>
        await _db.SearchAnnouncements.OrderBy(a => a.Path).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(SearchAnnouncement announcement) => _db.SearchAnnouncements.Add(announcement);

    public void Remove(SearchAnnouncement announcement) => _db.SearchAnnouncements.Remove(announcement);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
