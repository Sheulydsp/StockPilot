namespace StockPilot.Application.Categories;

public sealed record CategoryDto(
    int Id,
    string Name);

public sealed record CategoryListItemDto(
    int Id,
    string Name,
    int Count);