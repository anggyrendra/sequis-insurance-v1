namespace Sequis.Insurance.Application.Common;

/// <summary>
/// Standard envelope for every list response (Section 2): <c>{ "data": [ ... ] }</c>.
/// </summary>
public sealed class ListResponse<T>
{
    public ListResponse(IEnumerable<T> data) => Data = data.ToList();

    public IReadOnlyList<T> Data { get; }

    public static ListResponse<T> Empty() => new(Array.Empty<T>());
}

/// <summary>Pagination metadata returned alongside a page of data.</summary>
public sealed class PaginationMetadata
{
    public int Page { get; init; }

    public int PageSize { get; init; }

    public int TotalCount { get; init; }

    public int TotalPages { get; init; }

    public bool HasPrevious { get; init; }

    public bool HasNext { get; init; }

    public int FirstItemNumber { get; init; }

    public int LastItemNumber { get; init; }

    public static PaginationMetadata From<T>(PagedResult<T> result) => new()
    {
        Page = result.Page,
        PageSize = result.PageSize,
        TotalCount = result.TotalCount,
        TotalPages = result.TotalPages,
        HasPrevious = result.HasPrevious,
        HasNext = result.HasNext,
        FirstItemNumber = result.FirstItemNumber,
        LastItemNumber = result.LastItemNumber
    };
}

/// <summary>
/// Paginated list response: the <c>data</c> array required by Section 2 plus a
/// <c>pagination</c> object that drives the dashboard controls.
/// </summary>
public sealed class PagedResponse<T>
{
    public PagedResponse(IReadOnlyList<T> data, PaginationMetadata pagination)
    {
        Data = data;
        Pagination = pagination;
    }

    public IReadOnlyList<T> Data { get; }

    public PaginationMetadata Pagination { get; }

    public static PagedResponse<T> From<TItem>(PagedResult<TItem> result, Func<TItem, T> selector) =>
        new(result.Items.Select(selector).ToList(), PaginationMetadata.From(result));

    public static PagedResponse<T> Empty(int page, int pageSize) =>
        new(Array.Empty<T>(), PaginationMetadata.From(PagedResult<T>.Empty(page, pageSize)));
}
