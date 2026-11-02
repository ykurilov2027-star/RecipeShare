namespace RecipeShare.Application.DTOs;

/// <summary>A page of results with the total number of matching items.</summary>
/// <typeparam name="T">Type of the returned items.</typeparam>
/// <param name="Items">Items in the current page.</param>
/// <param name="Page">One-based current page.</param>
/// <param name="PageSize">Maximum number of items per page.</param>
/// <param name="TotalCount">Total number of matching items across all pages.</param>
public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount);
