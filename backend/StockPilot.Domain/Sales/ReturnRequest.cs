namespace StockPilot.Domain.Sales;

public sealed record Inspection(int? Received, int? Resellable);

public sealed class ReturnRequest
{
    private ReturnRequest() { }
    internal ReturnRequest(string reason, IReadOnlyDictionary<int, int> quantities)
    {
        Reason = reason.Trim();
        Lines = quantities.Select(q => new RequestedLine(q.Key, q.Value)).ToList();
        CreatedUtc = UpdatedUtc = DateTime.UtcNow;
    }

    public int Id { get; private set; }
    public int SaleId { get; private set; }
    public Sale Sale { get; private set; } = null!;
    public DateTime CreatedUtc { get; private set; }
    public DateTime UpdatedUtc { get; private set; }
    public string Status { get; private set; } = "Pending";
    public string Reason { get; private set; } = "";
    public string? RejectionReason { get; private set; }
    public int? SaleReturnId { get; private set; }
    public SaleReturn? Receipt { get; private set; }
    public List<RequestedLine> Lines { get; private set; } = [];
    public bool IsOpen => Status is "Pending" or "Approved" or "Received";

    internal void Transition(string next, string? explanation, IReadOnlyDictionary<int, Inspection>? inspection)
    {
        switch (Status, next)
        {
            case ("Pending", "Approved"):
            case ("Pending" or "Approved", "Cancelled"):
                break;
            case ("Pending", "Rejected"):
                if (string.IsNullOrWhiteSpace(explanation) || explanation.Length > 300)
                    throw new ArgumentException("Explain the rejection in up to 300 characters.");
                RejectionReason = explanation.Trim();
                break;
            case ("Approved", "Received"):
                if (inspection == null || inspection.Count != Lines.Count)
                    throw new ArgumentException("Enter both counts for each item.");
                foreach (var line in Lines)
                {
                    if (!inspection.TryGetValue(line.SaleLineId, out var counts) ||
                        counts?.Received is not int received || counts.Resellable is not int resellable)
                        throw new ArgumentException("Enter both counts for each item.");
                    if (received < 0 || received > line.Quantity)
                        throw new ArgumentException("Received quantity must be between zero and the quantity requested.");
                    if (resellable < 0 || resellable > received)
                        throw new ArgumentException("Resellable quantity must be between zero and the quantity received.");
                }
                if (!inspection.Values.Any(c => c.Received > 0))
                    throw new ArgumentException("Receive at least one unit before confirming inspection.");
                foreach (var line in Lines) line.Inspect(inspection[line.SaleLineId]);
                break;
            default:
                throw new ArgumentException($"Cannot change a {Status} request to {next}.");
        }
        Status = next;
        UpdatedUtc = DateTime.UtcNow;
    }

    internal void Complete(SaleReturn receipt)
    {
        Receipt = receipt;
        Status = "Refunded";
        UpdatedUtc = DateTime.UtcNow;
    }
}

public sealed class RequestedLine
{
    private RequestedLine() { }
    internal RequestedLine(int saleLineId, int quantity) => (SaleLineId, Quantity) = (saleLineId, quantity);
    public int ReturnRequestId { get; private set; }
    public int SaleLineId { get; private set; }
    public int Quantity { get; private set; }
    public int? Resellable { get; private set; }
    public int? Received { get; private set; }
    internal void Inspect(Inspection counts) => (Received, Resellable) = (counts.Received, counts.Resellable);
}
