namespace MC.DMS.SharedKernel.Pagination;

/// <summary>
/// Parameters for paginated queries.
/// </summary>
public record PaginationParams(int Page = 1, int PageSize = 20)
{
    /// <summary>
    /// Calculates the number of rows to skip for the current page.
    /// </summary>
    public int Offset => (Page - 1) * PageSize;
}
