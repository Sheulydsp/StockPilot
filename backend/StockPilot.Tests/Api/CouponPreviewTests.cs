using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StockPilot.Domain.Sales;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Tests.Api;

public class CouponPreviewTests
{
    [Fact]
    public async Task Preview_DuplicateLines_ReturnsDiscountWithoutChangingStockOrUses()
    {
        // Arrange
        using var factory = new StockPilotApiFactory();

        using var buyer = await ProfileApiTests.Buyer(
            factory,
            "preview@example.test");

        int originalStock;

        await using (var setup = factory.Services.CreateAsyncScope())
        {
            var db = setup.ServiceProvider
                .GetRequiredService<InventoryDbContext>();

            originalStock = (await db.Products
                .SingleAsync(p => p.Id == 1))
                .StockQuantity;

            db.Coupons.Add(new Coupon
            {
                Code = "SAVE20",
                Percentage = true,
                Value = 20m,
                UsageLimit = 1
            });

            await db.SaveChangesAsync();
        }

        var request = new
        {
            code = " save20 ",
            items = new[]
            {
                new { productId = 1, quantity = 1 },
                new { productId = 1, quantity = 2 }
            }
        };

        // Act and assert repeated previews
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var response = await buyer.PostAsJsonAsync(
                "/api/coupons/preview",
                request);

            Assert.Equal(
                HttpStatusCode.OK,
                response.StatusCode);

            var result = await response.Content
                .ReadFromJsonAsync<JsonElement>();

            Assert.Equal(
                "SAVE20",
                result.GetProperty("code").GetString());

            Assert.Equal(
                7.50m,
                result.GetProperty("discount").GetDecimal());

            Assert.Equal(
                30m,
                result.GetProperty("total").GetDecimal());
        }

        // Verify persisted database state
        await using var verify =
            factory.Services.CreateAsyncScope();

        var saved = verify.ServiceProvider
            .GetRequiredService<InventoryDbContext>();

        Assert.Equal(
            0,
            (await saved.Coupons.SingleAsync(
                c => c.Code == "SAVE20")).Uses);

        Assert.Equal(
            originalStock,
            (await saved.Products.SingleAsync(
                p => p.Id == 1)).StockQuantity);
    }
}