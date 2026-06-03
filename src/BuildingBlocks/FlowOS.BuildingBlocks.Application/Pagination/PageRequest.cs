namespace FlowOS.BuildingBlocks.Application.Pagination;

public sealed record PageRequest(int Page, int PageSize)
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    public static PageRequest Of(int page, int pageSize)
    {
        var validPage = Math.Max(1, page);
        var validSize = Math.Clamp(pageSize, 1, MaxPageSize);
        return new PageRequest(validPage, validSize);
    }

    public int Skip => (Page - 1) * PageSize;
}
