using StockPilot.Application.Products;
using StockPilot.Domain.Products;
using StockPilot.Domain.Sales;

namespace StockPilot.Application.Sales;

internal sealed record PreparedSale(
    Sale Sale,
    IReadOnlyList<(Product Product, int Quantity)> Items);

internal static class SalePreparationService
{
    internal static async Task<PreparedSale> PrepareAsync(
        ISaleProductLookup products,
        IReadOnlyList<SaleLineCommand> items,
        CancellationToken cancellationToken)
    {
        // Validate empty order
        if (items.Count == 0)
        {
            throw new ArgumentException(
                "A sale needs at least one item.",
                nameof(items));
        }

        // Validate product IDs and quantities
        if (items.Any(item =>
            item.ProductId <= 0 || item.Quantity <= 0))
        {
            throw new ArgumentException(
                "Sale items must have a valid product and quantity.",
                nameof(items));
        }

        // Combine duplicate products safely
        var requestedItems = items
            .GroupBy(item => item.ProductId)
            .Select(group =>
            {
                var total = group.Sum(
                    item => (long)item.Quantity);

                if (total > int.MaxValue)
                {
                    throw new ArgumentException(
                        "Combined quantity exceeds the allowed maximum.",
                        nameof(items));
                }

                return new SaleLineCommand(
                    group.Key,
                    (int)total);
            })
            .ToArray();

        // Store validated products and quantities
        var resolvedItems =
            new List<(Product Product, int Quantity)>(
                requestedItems.Length);

        // Retrieve all requested products in one query
        var ids = requestedItems
            .Select(item => item.ProductId)
            .ToArray();

        var byId = await products.GetByIdsAsync(
            ids,
            cancellationToken);

        // Validate product availability and stock
        foreach (var requested in requestedItems)
        {
            if (!byId.TryGetValue(
                    requested.ProductId,
                    out var product)
                || !product.IsActive)
            {
                throw new KeyNotFoundException(
                    $"Product {requested.ProductId} was not found.");
            }

            if (product.StockQuantity < requested.Quantity)
            {
                throw new InvalidOperationException(
                    $"Not enough stock for {product.Name}.");
            }

            resolvedItems.Add((
                product,
                requested.Quantity));
        }

        // Prepare sale lines without changing inventory
        var saleLines = new List<SaleLine>(
            resolvedItems.Count);

        foreach (var (product, quantity) in resolvedItems)
        {
            saleLines.Add(new SaleLine(
                product.Id,
                product.Sku,
                product.Name,
                quantity,
                product.UnitPrice,
                product.UnitCost));
        }

        return new PreparedSale(
            new Sale(saleLines),
            resolvedItems);
    }
}