using NexusCRM.Api.Contracts;

namespace NexusCRM.Api.Common;

public static class Paging
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    /// <summary>1-based page, clamped so a bad query string can never cause a 500.</summary>
    public static (int Page, int PageSize) Normalise(int page, int pageSize)
    {
        var normalisedPage = page < 1 ? 1 : page;
        var normalisedSize = pageSize < 1 ? DefaultPageSize : Math.Min(pageSize, MaxPageSize);
        return (normalisedPage, normalisedSize);
    }

    public static PageResponse<T> ToResponse<T>(IReadOnlyList<T> items, int page, int pageSize, int totalItems) =>
        new(items, page, pageSize, totalItems, totalItems == 0 ? 0 : (int)Math.Ceiling(totalItems / (double)pageSize));
}
