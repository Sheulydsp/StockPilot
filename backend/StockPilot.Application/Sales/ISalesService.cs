namespace StockPilot.Application.Sales;
using StockPilot.Application.Common;

public interface ISalesService
{
    Task<SaleReceiptDto> CreateAsync(CreateSaleCommand command, string actorId, string actorEmail, CancellationToken cancellationToken);
    Task<CustomerOrderDto> PlaceCustomerOrderAsync(PlaceCustomerOrderCommand command, string customerId,
        string customerEmail, CancellationToken cancellationToken);
    Task<PagedResult<CustomerOrderDto>> GetCustomerOrdersAsync(string customerId, int page, int pageSize, string? search, string sortBy, bool descending, CancellationToken cancellationToken, HistoryFilter? filter = null);
    Task<PagedResult<CustomerOrderDto>> GetAllCustomerOrdersAsync(int page, int pageSize, string? search, string sortBy, bool descending, CancellationToken cancellationToken, HistoryFilter? filter = null);
    Task<CustomerOrderDto> UpdateOrderStatusAsync(int id, string status, string actorId, string actorEmail, CancellationToken cancellationToken, string? courier = null, string? trackingNumber = null);
}
