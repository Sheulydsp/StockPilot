namespace StockPilot.Application.Common;

public sealed record HistoryFilter(DateTime? From, DateTime? Until, string? Status, bool Eligible, bool Descending);
