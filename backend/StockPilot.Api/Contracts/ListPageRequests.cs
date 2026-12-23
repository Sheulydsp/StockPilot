using System.ComponentModel.DataAnnotations;

namespace StockPilot.Api.Contracts;

public abstract class ListPageRequest
{
    [Range(1, 1_000_000)] public int Page { get; init; } = 1;
    [Range(1, 100)] public int PageSize { get; init; } = 10;
    [StringLength(100)] public string? Search { get; init; }
    [RegularExpression("(?i)^(asc|desc)$")] public virtual string Direction { get; init; } = "asc";
}

public sealed class ProductListPageRequest : ListPageRequest
{
    [RegularExpression("(?i)^(name|sku|price|stock)$")] public string SortBy { get; init; } = "name";
    [Range(0,int.MaxValue)] public int? CategoryId { get; init; }
    public decimal? MinPrice { get; init; }
    public decimal? MaxPrice { get; init; }
    public bool IncludeInactive { get; init; }
}

public sealed class CustomerOrderListPageRequest : HistoryPageRequest
{
    [RegularExpression("(?i)^(date|total|status)$")] public string SortBy { get; init; } = "date";
}

public sealed class CustomerDirectoryPageRequest : ListPageRequest
{
    [RegularExpression("(?i)^(email|status)$")] public string SortBy { get; init; } = "email";
}

public class HistoryPageRequest : ListPageRequest, IValidatableObject
{
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    [MaxLength(32)] public string? Status { get; init; }
    public bool Eligible { get; init; }
    [RegularExpression("(?i)^(asc|desc)$")] public override string Direction { get; init; } = "desc";

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (From > To) yield return new ValidationResult("Start date must not follow end date.", [nameof(From)]);
        if (To == DateOnly.MaxValue) yield return new ValidationResult("Choose an earlier end date.", [nameof(To)]);
    }

    public StockPilot.Application.Common.HistoryFilter Filter() => new(
        From?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
        To?.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
        Status, Eligible, Direction.Equals("desc", StringComparison.OrdinalIgnoreCase));
}
