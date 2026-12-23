using StockPilot.Domain.Sales;
using StockPilot.Application.Common;

namespace StockPilot.Application.Sales;

public interface ISaleRepository
{
    Task AddAndSaveAsync(Sale sale, string actorId, string actorEmail, CancellationToken cancellationToken);
    Task AddCustomerOrderAndSaveAsync(Sale sale, CancellationToken cancellationToken);
    Task<PagedResult<CustomerOrder>> GetCustomerOrdersAsync(string customerId, int page, int pageSize, string? search, string sortBy, bool descending, CancellationToken cancellationToken, HistoryFilter? filter = null);
    Task<PagedResult<CustomerOrder>> GetAllCustomerOrdersAsync(int page, int pageSize, string? search, string sortBy, bool descending, CancellationToken cancellationToken, HistoryFilter? filter = null);
    Task<CustomerOrder?> GetCustomerOrderByIdAsync(int id, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
    Task SaveOrderStatusChangeAsync(CustomerOrder order, string oldStatus, string actorId, string actorEmail, CancellationToken cancellationToken);
}
