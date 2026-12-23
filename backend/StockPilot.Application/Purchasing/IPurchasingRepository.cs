using StockPilot.Application.Common;
using StockPilot.Domain.Products;
using StockPilot.Domain.Purchasing;

namespace StockPilot.Application.Purchasing;

public interface IPurchasingRepository
{
    Task<PagedResult<Supplier>> GetSuppliersAsync(string? search, bool? active, int page, int pageSize, CancellationToken cancellationToken);
    Task<Supplier?> GetSupplierAsync(int id, CancellationToken cancellationToken);
    Task<bool> SupplierNameExistsAsync(string name, CancellationToken cancellationToken, int? exceptId = null);
    Task SaveSupplierAsync(Supplier supplier, string action, string before, string after, string actorId, string actorEmail, CancellationToken cancellationToken);
    Task AddSupplierAndSaveAsync(Supplier supplier, string actorId, string actorEmail, CancellationToken cancellationToken);
    Task<PagedResult<PurchaseOrder>> GetPurchaseOrdersAsync(
        string? search, int page, int pageSize, CancellationToken cancellationToken, HistoryFilter? filter = null);
    Task<PurchaseOrder?> GetPurchaseOrderForReceivingAsync(int id, CancellationToken cancellationToken);
    Task AddPurchaseOrderAndSaveAsync(PurchaseOrder order, string actorId, string actorEmail, CancellationToken cancellationToken);
    Task SaveReceiptAsync(PurchaseOrder order, IReadOnlyDictionary<int, Product> products,
        IReadOnlyDictionary<int, int> receivedByLineId, string oldStatus, string actorId, string actorEmail,
        CancellationToken cancellationToken);
}
