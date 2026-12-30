namespace StockPilot.Application.Finance.Commands;

public sealed record SetCostCommand(
    string Scope,
    int Id,
    decimal UnitCost,
    decimal? PreviousCost);

public sealed record AddExpenseCommand(
    DateOnly Date,
    string Description,
    decimal Amount);

public sealed record VoidExpenseCommand(
    int Id);

public sealed record AuditActor(
    string UserId,
    string Email);