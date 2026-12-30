using StockPilot.Application.Finance.Interfaces;

namespace StockPilot.Application.Finance.Commands;

public sealed class ProfitCommandService(
    IProfitWriteRepository repository) : IProfitCommandService
{
    private const decimal MaximumAmount =
        9999999999999999.99m;

    public async Task<ProfitCommandResult> SetCostAsync(
        SetCostCommand command,
        AuditActor actor,
        CancellationToken cancellationToken)
    {
        if (!IsValidAmount(command.UnitCost))
        {
            throw new ArgumentException(
                "Enter a non-negative cost with up to two decimal places.");
        }

        if (command.Scope is not ("products" or "lines"))
        {
            return ProfitCommandResult.NotFound;
        }

        return await repository.UpdateUnitCostAsync(
            command,
            actor,
            cancellationToken);
    }

    public async Task<ProfitCommandResult> AddExpenseAsync(
        AddExpenseCommand command,
        AuditActor actor,
        CancellationToken cancellationToken)
    {
        if (!IsValidAmount(command.Amount) ||
            command.Amount <= 0)
        {
            throw new ArgumentException(
                "Enter a positive expense with up to two decimal places.");
        }

        if (string.IsNullOrWhiteSpace(command.Description) ||
            command.Description.Length > 160)
        {
            throw new ArgumentException(
                "Enter an expense description of up to 160 characters.");
        }

        return await repository.InsertExpenseAsync(
            command,
            actor,
            cancellationToken);
    }

    public async Task<ProfitCommandResult> VoidExpenseAsync(
        VoidExpenseCommand command,
        AuditActor actor,
        CancellationToken cancellationToken)
    {
        return await repository.VoidExpenseAsync(
            command,
            actor,
            cancellationToken);
    }

    private static bool IsValidAmount(decimal amount)
    {
        return amount >= 0 &&
               amount <= MaximumAmount &&
               decimal.Round(amount, 2) == amount;
    }
}