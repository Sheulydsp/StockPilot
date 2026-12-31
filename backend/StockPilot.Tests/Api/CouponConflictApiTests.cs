using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Moq;
using StockPilot.Application.Sales;

namespace StockPilot.Tests.Api;

public class CouponConflictApiTests
{
    [Fact]
    public async Task PlaceOrder_CouponConflict_Returns409WithCouponDetails()
    {
        // Arrange
        var sales = new Mock<ISalesService>(
            MockBehavior.Strict);

        sales.Setup(s => s.PlaceCustomerOrderAsync(
                It.Is<PlaceCustomerOrderCommand>(
                    c => c.CouponCode == "LAST20"),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new CouponConflictException());

        using var factory = new StockPilotApiFactory
        {
            SalesService = sales.Object
        };

        using var buyer = await ProfileApiTests.Buyer(
            factory,
            "coupon@example.test");

        // Act
        using var response = await buyer.PostAsJsonAsync(
            "/api/orders",
            new
            {
                items = new[]
                {
                    new
                    {
                        productId = 1,
                        quantity = 1
                    }
                },
                couponCode = "LAST20",
                expectedTotal = 10m,
                recipientName = "Test Buyer",
                addressLine = "1 Main Street",
                city = "Oslo",
                postalCode = "0001"
            });

        // Assert HTTP status
        Assert.Equal(
            HttpStatusCode.Conflict,
            response.StatusCode);

        // Assert response content type
        Assert.Equal(
            "application/problem+json",
            response.Content.Headers.ContentType?.MediaType);

        // Deserialize error response
        var problem =
            await response.Content
                .ReadFromJsonAsync<ProblemDetails>();

        Assert.NotNull(problem);

        // Assert error details
        Assert.Equal(409, problem.Status);

        Assert.Equal(
            "Coupon changed",
            problem.Title);

        Assert.Equal(
            new CouponConflictException().Message,
            problem.Detail);
    }
}