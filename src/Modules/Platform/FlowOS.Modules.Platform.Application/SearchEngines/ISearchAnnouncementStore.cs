// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.SearchEngines;

namespace FlowOS.Modules.Platform.Application.SearchEngines;

public interface ISearchAnnouncementStore
{
    Task<IReadOnlyList<SearchAnnouncement>> GetAllAsync(CancellationToken cancellationToken);

    void Add(SearchAnnouncement announcement);

    void Remove(SearchAnnouncement announcement);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
