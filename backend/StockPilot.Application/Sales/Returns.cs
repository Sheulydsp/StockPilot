using StockPilot.Application.Common;
using StockPilot.Domain.Sales;

namespace StockPilot.Application.Sales;

public sealed record ReturnItem(int SaleLineId, int Quantity);
public sealed record ReturnReceipt(int Id, DateTime CreatedUtc, string ActorEmail, string Reason, decimal Amount,
    IReadOnlyList<ReturnItem> Items);
public sealed record ReturnableLine(int Id, string ProductName, string Sku, int Quantity, int ReturnedQuantity, int Available, decimal UnitPrice);
public sealed record ReturnSale(int Id, string OrderNumber, DateTime CreatedUtc, string? CustomerEmail,
    int Version, decimal Total, IReadOnlyList<ReturnableLine> Items, IReadOnlyList<ReturnReceipt> Returns)
{
    public static ReturnSale From(Sale sale) => new(sale.Id, sale.OrderNumber, sale.CreatedUtc,
        sale.CustomerOrder?.CustomerEmail, sale.ReturnVersion, sale.Total,
        sale.Items.OrderBy(l => l.Id).Select(l => new ReturnableLine(l.Id, l.ProductName, l.Sku, l.Quantity,
            l.ReturnedQuantity, sale.Available(l), l.UnitPrice)).ToArray(),
        sale.Returns.OrderByDescending(r => r.Id).Select(r => new ReturnReceipt(r.Id, r.CreatedUtc, r.ActorEmail,
            r.Reason, r.Amount, r.Lines.Select(l => new ReturnItem(l.SaleLineId, l.Quantity)).ToArray())).ToArray());
}

public interface IReturnRepository
{
    Task<PagedResult<ReturnSale>> ListAsync(string? search, bool returnedOnly, int page, int pageSize, CancellationToken token, HistoryFilter? filter = null);
    Task<ReturnSale> RecordAsync(int id, int version, string reason, IReadOnlyList<ReturnItem> items,
        string actorId, string actorEmail, CancellationToken token);
}
