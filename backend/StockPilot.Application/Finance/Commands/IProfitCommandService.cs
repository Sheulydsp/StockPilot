namespace StockPilot.Application.Finance.Commands;

public interface IProfitCommandService
{
    Task<ProfitCommandResult> SetCostAsync(
        SetCostCommand command,
        AuditActor actor,
        CancellationToken cancellationToken);

    Task<ProfitCommandResult> AddExpenseAsync(
        AddExpenseCommand command,
        AuditActor actor,
        CancellationToken cancellationToken);

    Task<ProfitCommandResult> VoidExpenseAsync(
        VoidExpenseCommand command,
        AuditActor actor,
        CancellationToken cancellationToken);
}