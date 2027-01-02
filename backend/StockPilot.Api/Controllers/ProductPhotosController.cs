using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using StockPilot.Application.Products;

namespace StockPilot.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/products")]
public sealed class ProductPhotosController(
    IProductPhotoQuery photos) : ControllerBase
{
    [HttpGet("{id:int}/photo/{version:guid}")]
    public async Task<IActionResult> Get(
        int id,
        Guid version,
        CancellationToken token)
    {
        var bytes = await photos.GetAsync(
            id,
            version,
            User.IsOperations(),
            token);

        if (bytes is null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "private, no-cache";

        return File(
            bytes,
            "image/jpeg",
            null,
            null,
            new EntityTagHeaderValue($"\"{version}\""));
    }
}