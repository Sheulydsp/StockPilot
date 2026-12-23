using StockPilot.Application.Common;
using StockPilot.Domain.Sales;

namespace StockPilot.Application.Sales;

public sealed record RequestLineDto(int SaleLineId, string ProductName, string Sku, decimal UnitPrice,
    int Purchased, int Quantity, int? Received, int? Resellable);
public sealed record RequestDto(int Id, int Version, string OrderNumber, string CustomerEmail, string Status,
    DateTime CreatedUtc, DateTime UpdatedUtc, string Reason, string? RejectionReason, int? ReceiptId,
    IReadOnlyList<RequestLineDto> Items)
{
    public decimal Amount => Items.Sum(l => l.UnitPrice * (l.Received ?? l.Quantity));

    public static RequestDto From(ReturnRequest request, Sale sale, string email)
    {
        var lines = sale.Items.ToDictionary(l => l.Id);
        return new(request.Id, sale.ReturnVersion, sale.OrderNumber, email, request.Status, request.CreatedUtc,
            request.UpdatedUtc, request.Reason, request.RejectionReason, request.SaleReturnId,
            request.Lines.OrderBy(l => l.SaleLineId).Select(l => new RequestLineDto(l.SaleLineId,
                lines[l.SaleLineId].ProductName, lines[l.SaleLineId].Sku, lines[l.SaleLineId].UnitPrice,
                lines[l.SaleLineId].Quantity, l.Quantity, l.Received, l.Resellable)).ToArray());
    }
}

public sealed record ReturnActor(string Id, string Email);
public interface IReturnRequests
{
    Task<PagedResult<RequestDto>> QueueAsync(string? status, int page, CancellationToken token, int? requestId = null, int pageSize = 10, string? search = null, HistoryFilter? filter = null, string? customerId = null);
    Task<RequestDto> SubmitAsync(int orderId, int version, string reason, IReadOnlyList<ReturnItem> items,
        ReturnActor actor, CancellationToken token);
    Task<RequestDto> ChangeAsync(int id, int version, string status, string? reason,
        IReadOnlyDictionary<int, Inspection>? inspection, ReturnActor actor, CancellationToken token);
}
