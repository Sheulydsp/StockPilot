using Microsoft.EntityFrameworkCore;
using StockPilot.Application.Common;
using StockPilot.Application.Products;
using StockPilot.Application.Sales;
using StockPilot.Domain.Audit;
using StockPilot.Domain.Notifications;
using StockPilot.Domain.Sales;

namespace StockPilot.Infrastructure.Persistence;

public sealed partial class ReturnRepository
{
    public async Task<PagedResult<RequestDto>> QueueAsync(string? status, int page, CancellationToken token, int? requestId = null, int pageSize = 10, string? search = null, HistoryFilter? filter = null, string? customerId = null)
    {
        var query = db.ReturnRequests.AsNoTracking();
        if (customerId != null) query = query.Where(r => r.Sale.CustomerOrder!.CustomerId == customerId);
        if (filter?.From is DateTime from) query = query.Where(r => r.CreatedUtc >= from);
        if (filter?.Until is DateTime until) query = query.Where(r => r.CreatedUtc < until);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToUpperInvariant();
            var number = int.TryParse(term.TrimStart('#'), out var id) ? id : -1;
            query = query.Where(r => r.Id == number || r.Sale.OrderNumber.Contains(term) ||
                r.Sale.CustomerOrder!.CustomerEmail.ToUpper().Contains(term));
        }
        if (requestId.HasValue) query = query.Where(r => r.Id == requestId.Value);
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(r => r.Status == status);
        var count = await query.CountAsync(token);
        var sorted = filter?.Descending == false ? query.OrderBy(r => r.CreatedUtc).ThenBy(r => r.Id)
            : query.OrderByDescending(r => r.CreatedUtc).ThenByDescending(r => r.Id);
        var rows = await sorted.Include(r => r.Lines).Include(r => r.Sale).ThenInclude(s => s.CustomerOrder)
            .Include(r => r.Sale).ThenInclude(s => s.Items).AsSplitQuery()
            .Skip((page - 1) * pageSize).Take(pageSize).ToArrayAsync(token);
        return new(rows.Select(r => RequestDto.From(r, r.Sale, r.Sale.CustomerOrder!.CustomerEmail)).ToArray(), page, pageSize, count);
    }

    public async Task<RequestDto> SubmitAsync(int orderId, int version, string reason, IReadOnlyList<ReturnItem> items,
        ReturnActor actor, CancellationToken token)
    {
        var sale = await Sales.SingleOrDefaultAsync(s => s.CustomerOrder != null &&
            s.CustomerOrder.Id == orderId && s.CustomerOrder.CustomerId == actor.Id, token)
            ?? throw new KeyNotFoundException("Order not found.");
        if (sale.ReturnVersion != version) throw new StockConflictException();
        var quantities = new Dictionary<int, int>();
        foreach (var item in items)
            if (item is null || !quantities.TryAdd(item.SaleLineId, item.Quantity))
                throw new ArgumentException("Choose distinct order lines.");
        var request = sale.RequestReturn(reason, quantities);
        return await CommitRequestAsync(sale, request, "New", actor, token);
    }

    public async Task<RequestDto> ChangeAsync(int id, int version, string status, string? reason,
        IReadOnlyDictionary<int, Inspection>? inspection, ReturnActor actor, CancellationToken token)
    {
        var query = Sales.Where(s => s.Requests.Any(r => r.Id == id));
        if (status == "Cancelled")
            query = query.Where(s => s.CustomerOrder!.CustomerId == actor.Id);
        else
            query = query.Where(s => s.CustomerOrder!.CustomerId != actor.Id);
        var sale = await query.SingleOrDefaultAsync(token) ?? throw new KeyNotFoundException("Return request not found.");
        if (sale.ReturnVersion != version) throw new StockConflictException();
        var request = sale.Requests.Single(r => r.Id == id);
        var before = request.Status;
        if (status == "Refunded")
        {
            var receipt = sale.RefundRequest(request, actor.Email);
            var restock = request.Lines.ToDictionary(l => l.SaleLineId, l => l.Resellable!.Value);
            await ApplyRefundAsync(sale, receipt, restock, actor.Id, actor.Email, token);
        }
        else sale.ChangeRequest(request, status, reason, inspection);
        return await CommitRequestAsync(sale, request, before, actor, token);
    }

    private async Task<RequestDto> CommitRequestAsync(Sale sale, ReturnRequest request, string before,
        ReturnActor actor, CancellationToken token)
    {
        var email = sale.CustomerOrder!.CustomerEmail;
        var detail = request.Status switch
        {
            "Rejected" => request.RejectionReason,
            "Approved" => "Please contact the store to arrange the return.",
            "Received" => "Your returned items have been inspected.",
            "Refunded" => $"Refund recorded: USD {request.Receipt!.Amount:F2}. Check My orders for payment details.",
            _ => "View details in My Orders."
        };
        db.CustomerNotifications.Add(new(sale.CustomerOrder.CustomerId, sale.OrderNumber,
            $"Return {request.Status.ToLowerInvariant()}", detail ?? "View details in My orders."));
        db.EmailOutbox.Add(new EmailOutboxMessage(email, $"Return for {sale.OrderNumber}: {request.Status}",
            $"Your return request for {sale.OrderNumber} is now {request.Status}. {detail}"));
        db.AuditEntries.Add(new AuditEntry("Sale", sale.Id, sale.OrderNumber, actor.Id, actor.Email,
            request.Id == 0 ? "Return requested" : $"Return request #{request.Id}", before, request.Status));
        await SaveAsync(token);
        await updates.NotifyAsync(sale.CustomerOrder.CustomerId);
        return RequestDto.From(request, sale, email);
    }
}
