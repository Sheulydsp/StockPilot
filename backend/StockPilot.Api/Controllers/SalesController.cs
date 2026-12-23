using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StockPilot.Api.Contracts;
using StockPilot.Application.Sales;
using StockPilot.Application.Products;
using System.Security.Claims;

namespace StockPilot.Api.Controllers;

[ApiController]
[Authorize(Roles = StockPilotRoles.Management)]
[Route("api/sales")]
public sealed class SalesController(ISalesService sales) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<SaleReceiptDto>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SaleReceiptDto>> Create(CreateSaleRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var command = new CreateSaleCommand(request.Items
                .Select(item => new SaleLineCommand(item.ProductId, item.Quantity)).ToArray());
            var receipt = await sales.CreateAsync(command,
                User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
                User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "", cancellationToken);
            return Created($"/api/sales/{receipt.Id}", receipt);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid sale", Detail = exception.Message, Status = StatusCodes.Status400BadRequest });
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Sale rejected", Detail = exception.Message, Status = StatusCodes.Status400BadRequest });
        }
        catch (StockConflictException exception)
        {
            return Conflict(new ProblemDetails { Title = "Stock changed", Detail = exception.Message, Status = StatusCodes.Status409Conflict });
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new ProblemDetails { Title = "Product not found", Detail = exception.Message, Status = StatusCodes.Status404NotFound });
        }
    }
}
