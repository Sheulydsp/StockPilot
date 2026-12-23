using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StockPilot.Api.Contracts;
using StockPilot.Application.Products;
using System.Security.Claims;
using StockPilot.Application.Common;

namespace StockPilot.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/products")]
public sealed class ProductsController(IInventoryService inventory) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<StockPilot.Application.Common.PagedResult<ProductDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<StockPilot.Application.Common.PagedResult<ProductDto>>> GetAll(
        [FromQuery] ProductListPageRequest request, CancellationToken cancellationToken)
    {
        if (request.MinPrice < 0 || request.MaxPrice < 0 || request.MinPrice > request.MaxPrice)
            return Problem(statusCode: 400, detail: "Choose a valid price range.");
        var admin = User.IsOperations();
        var sort = !admin && request.SortBy.Equals("stock", StringComparison.OrdinalIgnoreCase) ? "name" : request.SortBy;
        var page = await inventory.GetProductsAsync(request.Page, request.PageSize, request.Search, sort,
            request.Direction.Equals("desc", StringComparison.OrdinalIgnoreCase),
            admin && request.IncludeInactive, cancellationToken, new(request.CategoryId, request.MinPrice, request.MaxPrice));
        if (admin) return Ok(page);
        return Ok(new PagedResult<object>(page.Items.Select(PublicProduct).ToArray(), page.Page, page.PageSize, page.TotalCount));
    }

    private static object PublicProduct(ProductDto p) => new {
        p.Id, p.Sku, p.Name, p.Description, p.UnitPrice, p.CategoryId, p.CategoryName, p.PhotoVersion, Available = p.StockQuantity > 0
    };

    [HttpGet("summary"), Authorize(Roles = StockPilotRoles.Operations)]
    public async Task<ActionResult<InventorySummaryDto>> GetSummary(CancellationToken cancellationToken) =>
        Ok(await inventory.GetSummaryAsync(cancellationToken));

    [HttpGet("{id:int}")]
    [ProducesResponseType<ProductDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProductDto>> GetById(int id, CancellationToken cancellationToken)
    {
        var product = await inventory.GetProductByIdAsync(id, cancellationToken);
        return product is null || (!product.IsActive && !User.IsOperations()) ? NotFound() : Ok(User.IsOperations() ? product : PublicProduct(product));
    }

    [HttpPut("{id:int}"), RequestSizeLimit(7_200_000)]
    [Authorize(Roles = StockPilotRoles.Operations)]
    public async Task<ActionResult<ProductDto>> Update(int id, UpdateProductRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var command = new UpdateProductCommand(request.Sku, request.Name, request.Description, request.UnitPrice, request.ReorderLevel, request.Catalog?.Prepare());
            var product = await inventory.UpdateProductAsync(id, command,
                User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
                User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "", cancellationToken);
            return product is null ? NotFound() : Ok(User.IsOperations() ? product : PublicProduct(product));
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Title = "SKU already exists", Detail = exception.Message, Status = StatusCodes.Status409Conflict });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid product", Detail = exception.Message, Status = StatusCodes.Status400BadRequest });
        }
        catch (StockConflictException exception)
        {
            return Conflict(new ProblemDetails { Title = "Product changed", Detail = exception.Message, Status = StatusCodes.Status409Conflict });
        }
    }

    [HttpPut("{id:int}/activation")]
    [Authorize(Roles = StockPilotRoles.Operations)]
    public async Task<ActionResult<ProductDto>> SetActive(int id, SetProductActiveRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var product = await inventory.SetProductActiveAsync(id, request.IsActive,
                User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
                User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "", cancellationToken);
            return product is null ? NotFound() : Ok(User.IsOperations() ? product : PublicProduct(product));
        }
        catch (StockConflictException exception)
        {
            return Conflict(new ProblemDetails { Title = "Product changed", Detail = exception.Message, Status = StatusCodes.Status409Conflict });
        }
    }

    [HttpPost, RequestSizeLimit(7_200_000)]
    [Authorize(Roles = StockPilotRoles.Operations)]
    [ProducesResponseType<ProductDto>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProductDto>> Create(CreateProductRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var command = new CreateProductCommand(request.Sku, request.Name, request.Description,
                request.UnitPrice, request.InitialStock, request.ReorderLevel, request.Catalog?.Prepare());
            var product = await inventory.CreateProductAsync(command, cancellationToken);
            return CreatedAtAction(nameof(GetById), new { id = product.Id }, product);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Title = "SKU already exists", Detail = exception.Message, Status = StatusCodes.Status409Conflict });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid product", Detail = exception.Message, Status = StatusCodes.Status400BadRequest });
        }
    }

    [HttpPost("{id:int}/stock-adjustments")]
    [Authorize(Roles = StockPilotRoles.Operations)]
    [ProducesResponseType<ProductDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProductDto>> AdjustStock(int id, AdjustStockRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var product = await inventory.AdjustStockAsync(id, new AdjustStockCommand(request.QuantityChange),
                User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "", User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "", cancellationToken);
            return product is null ? NotFound() : Ok(User.IsOperations() ? product : PublicProduct(product));
        }
        catch (ArgumentOutOfRangeException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid stock adjustment", Detail = exception.Message, Status = StatusCodes.Status400BadRequest });
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Stock adjustment rejected", Detail = exception.Message, Status = StatusCodes.Status400BadRequest });
        }
        catch (StockConflictException exception)
        {
            return Conflict(new ProblemDetails { Title = "Stock changed", Detail = exception.Message, Status = StatusCodes.Status409Conflict });
        }
    }
}
