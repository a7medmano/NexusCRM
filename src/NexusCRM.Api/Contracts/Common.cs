namespace NexusCRM.Api.Contracts;

/// <summary>Every list endpoint answers in this shape: the page, and enough to page further.</summary>
public sealed record PageResponse<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalItems,
    int TotalPages);
