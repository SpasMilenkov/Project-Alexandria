namespace Alexandria.Dto.Files;

public class PaginatedResult<T>
{
    public ICollection<T> Items { get; set; } = new List<T>();

    /// <summary>Counted from 1.</summary>
    public int CurrentPage { get; set; }
    public int PageSize { get; set; }
    public int TotalCount { get; set; }
    public int TotalPages { get; set; }
    public bool HasPrevious => CurrentPage > 1;
    public bool HasNext => CurrentPage < TotalPages;
}