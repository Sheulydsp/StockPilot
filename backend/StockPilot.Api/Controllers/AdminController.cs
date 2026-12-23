using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockPilot.Api.Contracts;
using StockPilot.Infrastructure.Persistence;
using StockPilot.Application.Common;

namespace StockPilot.Api.Controllers;

[ApiController]
[Route("api/admin")]
[Authorize(Roles = StockPilotRoles.Management)]
public sealed class AdminController(AuthDbContext authDatabase, InventoryDbContext database) : ControllerBase
{
    [HttpGet("customers")]
    public async Task<ActionResult<PagedResult<AdminCustomerDto>>> Customers(
        [FromQuery] CustomerDirectoryPageRequest request, CancellationToken cancellationToken)
    {
        var roleId = await authDatabase.Roles.Where(role => role.Name == StockPilotRoles.Customer)
            .Select(role => role.Id).SingleAsync(cancellationToken);
        var query = authDatabase.Users.AsNoTracking().Where(user => authDatabase.UserRoles
            .Any(userRole => userRole.UserId == user.Id && userRole.RoleId == roleId));
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            query = query.Where(user => (user.Email ?? user.UserName ?? "").Contains(term));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var descending = request.Direction.Equals("desc", StringComparison.OrdinalIgnoreCase);
        IOrderedQueryable<Microsoft.AspNetCore.Identity.IdentityUser> ordered = (request.SortBy.ToLowerInvariant(), descending) switch
        {
            ("status", false) => query.OrderBy(user => user.EmailConfirmed),
            ("status", true) => query.OrderByDescending(user => user.EmailConfirmed),
            ("email", true) => query.OrderByDescending(user => user.Email),
            _ => query.OrderBy(user => user.Email)
        };
        var items = await ordered.ThenBy(user => user.Id).Skip((request.Page - 1) * request.PageSize).Take(request.PageSize)
            .Select(user => new AdminCustomerDto(user.Email ?? user.UserName ?? "", user.EmailConfirmed))
            .ToArrayAsync(cancellationToken);
        return Ok(new PagedResult<AdminCustomerDto>(items, request.Page, request.PageSize, totalCount));
    }

    [HttpGet("security"), Authorize(Roles = StockPilotRoles.Admin)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Security([FromQuery] HistoryPageRequest q, CancellationToken token)
    {
        var filter = q.Filter();
        var query = authDatabase.SecurityEvents.AsNoTracking();
        if (filter.From is DateTime from) query = query.Where(e => e.OccurredUtc >= from);
        if (filter.Until is DateTime until) query = query.Where(e => e.OccurredUtc < until);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var term = q.Search.Trim().ToUpperInvariant();
            query = query.Where(e => e.Action.ToUpper().Contains(term) || e.Actor.ToUpper().Contains(term)
                || e.Account.ToUpper().Contains(term) || e.Detail.ToUpper().Contains(term));
        }
        var count = await query.CountAsync(token);
        var sorted = filter.Descending ? query.OrderByDescending(e => e.Id) : query.OrderBy(e => e.Id);
        var items = await sorted.Skip((q.Page - 1) * q.PageSize).Take(q.PageSize).ToArrayAsync(token);
        return Ok(new PagedResult<StockPilot.Domain.Audit.SecurityEvent>(items, q.Page, q.PageSize, count));
    }

    [HttpGet("audit/history")]
    public async Task<ActionResult<PagedResult<AuditEventDto>>> History([FromQuery] HistoryPageRequest q, CancellationToken token)
    {
        var filter = q.Filter();
        var query = database.AuditEntries.AsNoTracking();
        if (filter.From is DateTime from) query = query.Where(a => a.OccurredUtc >= from);
        if (filter.Until is DateTime until) query = query.Where(a => a.OccurredUtc < until);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var text = q.Search.Trim().ToUpperInvariant();
            query = query.Where(a => a.EntityLabel.ToUpper().Contains(text) || a.Action.ToUpper().Contains(text)
                || a.ActorEmail.ToUpper().Contains(text));
        }
        var total = await query.CountAsync(token);
        var ordered = filter.Descending ? query.OrderByDescending(a => a.OccurredUtc) : query.OrderBy(a => a.OccurredUtc);
        var rows = await ordered.ThenBy(a => a.Id).Skip((q.Page - 1) * q.PageSize).Take(q.PageSize)
            .Select(a => new AuditEventDto(a.Id, a.EntityType, a.EntityLabel, a.ActorEmail, a.Action, a.OldValue, a.NewValue, a.OccurredUtc))
            .ToArrayAsync(token);
        return Ok(new PagedResult<AuditEventDto>(rows, q.Page, q.PageSize, total));
    }

    [HttpGet("audit")]
    public async Task<ActionResult<IReadOnlyList<AuditEventDto>>> Audit(CancellationToken cancellationToken)
    {
        var events = await database.AuditEntries.AsNoTracking().OrderByDescending(item => item.OccurredUtc)
            .Take(200).Select(item => new AuditEventDto(item.Id, item.EntityType, item.EntityLabel, item.ActorEmail,
                item.Action, item.OldValue, item.NewValue, item.OccurredUtc))
            .ToArrayAsync(cancellationToken);
        return Ok(events);
    }
}

public sealed record AdminCustomerDto(string Email, bool EmailConfirmed);
public sealed record AuditEventDto(long Id, string EntityType, string EntityLabel, string ActorEmail,
    string Action, string OldValue, string NewValue, DateTime OccurredUtc);
