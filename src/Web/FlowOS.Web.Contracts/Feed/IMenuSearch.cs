// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;

namespace FlowOS.Web.Feed;

/// <summary>A cell of the person's feed, under the name the feed shows it by.</summary>
public sealed record MenuSearchCell(string Id, string Name);

/// <summary>Href is the page of the row itself, given to a host that has no filtered cell (the app, #14125); null = the row opens its cell.</summary>
public sealed record MenuSearchRow(string Title, DateTimeOffset FeedTime, bool HasTime, string? Href = null);

/// <summary>One cell's (or, on a cell with sub-views, one sub-view's) share of an answer: how many of its rows match and the first of them. ViewId opens the sub-view; null opens the cell.</summary>
public sealed record MenuSearchHit(string GroupId, string Name, int Count, IReadOnlyList<MenuSearchRow> Top, string? ViewId = null);

/// <summary>«Шукати в усьому» of «Меню»: the cells the person reaches, asked once, and the rows of all of them that match, asked when the person confirms.</summary>
public interface IMenuSearch
{
    Task<IReadOnlyList<MenuSearchCell>> GetCellsAsync(ClaimsPrincipal user, CancellationToken cancellationToken);

    Task<IReadOnlyList<MenuSearchHit>> SearchAsync(ClaimsPrincipal user, string query, CancellationToken cancellationToken);
}
