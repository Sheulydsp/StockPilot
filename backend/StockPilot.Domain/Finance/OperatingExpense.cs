namespace StockPilot.Domain.Finance;

public sealed class OperatingExpense
{
    private OperatingExpense() { }

    public OperatingExpense(DateOnly date, string description, decimal amount, string actorEmail)
    {
        Date = date;
        Description = description.Trim();
        Amount = amount;
        ActorEmail = actorEmail;
    }

    public int Id { get; private set; }
    public DateOnly Date { get; private set; }
    public string Description { get; private set; } = "";
    public decimal Amount { get; private set; }
    public string ActorEmail { get; private set; } = "";
    public bool Voided { get; private set; }
    public void Void() => Voided = true;
}
