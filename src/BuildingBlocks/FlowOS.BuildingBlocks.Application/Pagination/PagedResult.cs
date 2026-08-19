// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Application.Pagination;

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int TotalCount,
    int Page,
    int PageSize)
{
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling((double)TotalCount / PageSize);
    public bool HasNextPage => Page < TotalPages;
    public bool HasPreviousPage => Page > 1;

    public static PagedResult<T> From(IReadOnlyList<T> items, int totalCount, PageRequest request)
        => new(items, totalCount, request.Page, request.PageSize);
}
