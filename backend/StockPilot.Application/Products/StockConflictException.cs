namespace StockPilot.Application.Products;

public sealed class StockConflictException() : Exception(
    "Stock changed while this request was being processed. Refresh the product list and try again.");
