using Microsoft.EntityFrameworkCore;
using StockPilot.Application.Finance.Commands;
using StockPilot.Application.Finance.Interfaces;
using StockPilot.Domain.Audit;
using StockPilot.Domain.Finance;
using StockPilot.Domain.Sales;

namespace StockPilot.Infrastructure.Persistence;

public sealed class ProfitWriteRepository(
    InventoryDbContext db) : IProfitWriteRepository
{
    public async Task<ProfitCommandResult> UpdateUnitCostAsync(
        SetCostCommand command,
        AuditActor actor,
        CancellationToken cancellationToken)
    {
        string label;
        string entityType;

        if (command.Scope == "products")
        {
            var product = await db.Products.FindAsync(
                [command.Id], cancellationToken);

            if (product == null)
                return ProfitCommandResult.NotFound;

            if (command.PreviousCost != product.UnitCost)
                return ProfitCommandResult.Conflict;

            product.SetUnitCost(command.UnitCost);

            label = product.Sku;
            entityType = "Product";
        }
        else if (command.Scope == "lines")
        {
            var line = await db.Set<SaleLine>().FindAsync(
                [command.Id], cancellationToken);

            if (line == null)
                return ProfitCommandResult.NotFound;

            if (command.PreviousCost != line.UnitCost)
                return ProfitCommandResult.Conflict;

            line.CorrectUnitCost(command.UnitCost);

            label = line.Sku;
            entityType = "Sale line";
        }
        else
        {
            return ProfitCommandResult.NotFound;
        }

        AddAuditEntry(
            entityType,
            command.Id,
            label,
            actor,
            "Unit cost changed",
            command.PreviousCost?.ToString("F2") ?? "Unknown",
            command.UnitCost.ToString("F2"));

        return await SaveChangesAsync(cancellationToken);
    }

    public async Task<ProfitCommandResult> InsertExpenseAsync(
        AddExpenseCommand command,
        AuditActor actor,
        CancellationToken cancellationToken)
    {
        var expense = new OperatingExpense(
            command.Date,
            command.Description,
            command.Amount,
            actor.Email);

        await using var transaction =
            await db.Database.BeginTransactionAsync(
                cancellationToken);

        try
        {
            db.OperatingExpenses.Add(expense);

            await db.SaveChangesAsync(cancellationToken);

            AddAuditEntry(
                "Expense",
                expense.Id,
                expense.Description,
                actor,
                "Expense added",
                "None",
                $"{expense.Date:yyyy-MM-dd} USD {expense.Amount:F2}");

            await db.SaveChangesAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);

            return ProfitCommandResult.Success;
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(
                CancellationToken.None);

            return ProfitCommandResult.Conflict;
        }
    }

    public async Task<ProfitCommandResult> VoidExpenseAsync(
        VoidExpenseCommand command,
        AuditActor actor,
        CancellationToken cancellationToken)
    {
        var expense = await db.OperatingExpenses.FindAsync(
            [command.Id], cancellationToken);

        if (expense == null)
            return ProfitCommandResult.NotFound;

        if (expense.Voided)
            return ProfitCommandResult.Success;

        expense.Void();

        AddAuditEntry(
            "Expense",
            expense.Id,
            expense.Description,
            actor,
            "Expense voided",
            $"{expense.Amount:F2}",
            "Void");

        return await SaveChangesAsync(cancellationToken);
    }

    private void AddAuditEntry(
        string entityType,
        int entityId,
        string label,
        AuditActor actor,
        string action,
        string oldValue,
        string newValue)
    {
        db.AuditEntries.Add(new AuditEntry(
            entityType,
            entityId,
            label,
            actor.UserId,
            actor.Email,
            action,
            oldValue,
            newValue));
    }

    private async Task<ProfitCommandResult> SaveChangesAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);

            return ProfitCommandResult.Success;
        }
        catch (DbUpdateConcurrencyException)
        {
            return ProfitCommandResult.Conflict;
        }
    }
}