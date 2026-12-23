using StockPilot.Application.Common;
namespace StockPilot.Application.Purchasing;

public interface IPurchasingService
{
    Task<PagedResult<SupplierDto>> GetSuppliersAsync(string? search, bool? active, int page, int pageSize, CancellationToken cancellationToken);
    Task<SupplierDto> UpdateSupplierAsync(int id, CreateSupplierCommand command, string actorId, string actorEmail, CancellationToken cancellationToken);
    Task<SupplierDto> SetSupplierActiveAsync(int id, bool active, string actorId, string actorEmail, CancellationToken cancellationToken);
    Task<SupplierDto> CreateSupplierAsync(CreateSupplierCommand command, string actorId, string actorEmail, CancellationToken cancellationToken);
    Task<PagedResult<PurchaseOrderDto>> GetPurchaseOrdersAsync(
        string? search, int page, int pageSize, CancellationToken cancellationToken, HistoryFilter? filter = null);
    Task<PurchaseOrderDto> CreatePurchaseOrderAsync(CreatePurchaseOrderCommand command, string actorId, string actorEmail, CancellationToken cancellationToken);
    Task<PurchaseOrderDto> ReceivePurchaseOrderAsync(int id, ReceivePurchaseOrderCommand command, string actorId, string actorEmail, CancellationToken cancellationToken);
}
