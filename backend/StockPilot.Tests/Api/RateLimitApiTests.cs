using System.Net;
using System.Net.Http.Json;

namespace StockPilot.Tests.Api;

public sealed class RateLimitApiTests
{
    [Fact]
    public async Task ResendConfirmation_ReturnsTooManyRequestsAfterLimit()
    {
        using var factory = new StockPilotApiFactory();
        using var client = factory.CreateClient();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            var accepted = await client.PostAsJsonAsync("/api/auth/resend-confirmation", new { email = "missing@example.test" });
            Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        }

        var limited = await client.PostAsJsonAsync("/api/auth/resend-confirmation", new { email = "missing@example.test" });
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("application/problem+json", limited.Content.Headers.ContentType?.MediaType);
    }
}
