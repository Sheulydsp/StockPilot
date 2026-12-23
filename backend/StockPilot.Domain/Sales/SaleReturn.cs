namespace StockPilot.Domain.Sales;

public sealed class SaleReturn
{
    private SaleReturn() { }

    internal SaleReturn(string reason, string actorEmail, List<ReturnLine> lines)
    {
        Reason = reason.Trim();
        ActorEmail = actorEmail;
        CreatedUtc = DateTime.UtcNow;
        Lines = lines;
    }

    public int Id { get; private set; }
    public int SaleId { get; private set; }
    public DateTime CreatedUtc { get; private set; }
    public string Reason { get; private set; } = "";
    public string ActorEmail { get; private set; } = "";
    public List<ReturnLine> Lines { get; private set; } = [];
    public decimal Amount => Lines.Sum(l => l.UnitPrice * l.Quantity);
}

public sealed class ReturnLine
{
    private ReturnLine() { }

    internal ReturnLine(SaleLine line, int quantity)
    {
        SaleLineId = line.Id;
        UnitPrice = line.UnitPrice;
        Quantity = quantity;
    }

    public int Id { get; private set; }
    public int SaleReturnId { get; private set; }
    public int SaleLineId { get; private set; }
    public int Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
}
