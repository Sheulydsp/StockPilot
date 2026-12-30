using StockPilot.Application.Finance.Commands;

namespace StockPilot.Application.Finance.Interfaces;

public interface IProfitWriteRepository
{
    Task<ProfitCommandResult> UpdateUnitCostAsync(
        SetCostCommand command,
        AuditActor actor,
        CancellationToken cancellationToken);

    Task<ProfitCommandResult> InsertExpenseAsync(
        AddExpenseCommand command,
        AuditActor actor,
        CancellationToken cancellationToken);

    Task<ProfitCommandResult> VoidExpenseAsync(
        VoidExpenseCommand command,
        AuditActor actor,
        CancellationToken cancellationToken);
}