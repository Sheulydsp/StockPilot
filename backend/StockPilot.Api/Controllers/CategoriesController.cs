using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StockPilot.Application.Categories;

namespace StockPilot.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/categories")]
public sealed class CategoriesController(
    ICategoryService categories) : ControllerBase
{
    public sealed record Input(
        [Required, StringLength(80)] string Name);

    // Retrieve categories
    [HttpGet]
    public async Task<IActionResult> List(
        CancellationToken token)
    {
        var result = await categories.ListAsync(
            User.IsOperations(),
            token);

        return Ok(result);
    }

    // Create a category
    [HttpPost]
    [Authorize(Roles = StockPilotRoles.Operations)]
    public async Task<IActionResult> Create(
        Input input,
        CancellationToken token)
    {
        var outcome = await categories.CreateAsync(
            input.Name,
            token);

        return ToResponse(outcome);
    }

    // Rename an existing category
    [HttpPut("{id:int}")]
    [Authorize(Roles = StockPilotRoles.Operations)]
    public async Task<IActionResult> Rename(
        int id,
        Input input,
        CancellationToken token)
    {
        var outcome = await categories.RenameAsync(
            id,
            input.Name,
            token);

        return ToResponse(outcome);
    }

    // Convert application outcomes into HTTP responses
    private IActionResult ToResponse(
        CategorySaveOutcome outcome)
    {
        return outcome.Result switch
        {
            CategorySaveResult.Saved
                when outcome.Category is not null
                => Ok(outcome.Category),

            CategorySaveResult.NotFound
                => NotFound(),

            CategorySaveResult.DuplicateName
                => Problem(
                    statusCode: 409,
                    detail: "Could not save this category. Check for a duplicate name."),

            _ => throw new InvalidOperationException(
                "Unexpected category save outcome.")
        };
    }

    // Delete a category
    [HttpDelete("{id:int}")]
    [Authorize(Roles = StockPilotRoles.Operations)]
    public async Task<IActionResult> Delete(
        int id,
        CancellationToken token)
    {
        var result = await categories.DeleteAsync(
            id,
            token);

        return result switch
        {
            CategoryDeleteResult.Deleted
                => NoContent(),

            CategoryDeleteResult.NotFound
                => NotFound(),

            CategoryDeleteResult.InUse
                => Problem(
                    statusCode: 409,
                    detail: "Reassign all products in this category before deleting it."),

            _ => throw new InvalidOperationException(
                "Unexpected category delete result.")
        };
    }
}