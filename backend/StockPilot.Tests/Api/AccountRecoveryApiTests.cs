using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Tests.Api;

public sealed class AccountRecoveryApiTests
{
    [Fact]
    public async Task Registration_RequiresEmailConfirmationBeforeSignIn()
    {
        using var factory = new StockPilotApiFactory();
        using var client = factory.CreateClient();
        var email = $"register-{Guid.NewGuid():N}@example.test";

        var registration = await client.PostAsJsonAsync("/api/auth/register", new { email, password = "Customer123" });
        Assert.Equal(HttpStatusCode.OK, registration.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/auth/login", new { email, password = "Customer123" })).StatusCode);

        var token = await GetOutboxTokenAsync(factory, email, "Confirm your StockPilot account");
        var confirmation = await client.PostAsJsonAsync("/api/auth/confirm-email", new { email, token });
        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsJsonAsync("/api/auth/login", new { email, password = "Customer123" })).StatusCode);
    }

    [Fact]
    public async Task PasswordReset_ChangesPasswordAndTokenIsSingleUse()
    {
        using var factory = new StockPilotApiFactory();
        using var client = factory.CreateClient();
        var email = $"reset-{Guid.NewGuid():N}@example.test";
        const string oldPassword = "Customer123";
        const string newPassword = "UpdatedCustomer123";

        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsJsonAsync("/api/auth/register", new { email, password = oldPassword })).StatusCode);
        var confirmationToken = await GetOutboxTokenAsync(factory, email, "Confirm your StockPilot account");
        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsJsonAsync("/api/auth/confirm-email", new { email, token = confirmationToken })).StatusCode);

        var forgotResponse = await client.PostAsJsonAsync("/api/auth/forgot-password", new { email });
        Assert.Equal(HttpStatusCode.OK, forgotResponse.StatusCode);
        var resetToken = await GetOutboxTokenAsync(factory, email, "Reset your StockPilot password");

        var resetResponse = await client.PostAsJsonAsync("/api/auth/reset-password", new { email, token = resetToken, newPassword });
        Assert.Equal(HttpStatusCode.OK, resetResponse.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync("/api/auth/reset-password", new { email, token = resetToken, newPassword = "AnotherPassword123" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/auth/login", new { email, password = oldPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsJsonAsync("/api/auth/login", new { email, password = newPassword })).StatusCode);
    }

    [Fact]
    public async Task ForgotPassword_ReturnsSameResponseForUnknownEmail()
    {
        using var factory = new StockPilotApiFactory();
        using var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/forgot-password", new { email = "missing@example.test" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("If an account exists", (await response.Content.ReadAsStringAsync()));
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        Assert.Empty(await database.EmailOutbox.ToListAsync());
    }

    [Fact]
    public async Task ResendConfirmation_QueuesLinkForUnconfirmedAccountAndUsesGenericResponse()
    {
        using var factory = new StockPilotApiFactory();
        using var client = factory.CreateClient();
        var email = $"resend-{Guid.NewGuid():N}@example.test";
        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsJsonAsync("/api/auth/register", new { email, password = "Customer123" })).StatusCode);

        var resend = await client.PostAsJsonAsync("/api/auth/resend-confirmation", new { email });
        Assert.Equal(HttpStatusCode.OK, resend.StatusCode);
        Assert.Contains("If an unconfirmed account exists", await resend.Content.ReadAsStringAsync());
        Assert.NotNull(await GetOutboxTokenAsync(factory, email, "Confirm your StockPilot account"));
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        Assert.Equal(2, await database.EmailOutbox.CountAsync(message => message.Recipient == email));
    }

    [Fact]
    public async Task ResendConfirmation_DoesNotQueueForUnknownOrConfirmedAccounts()
    {
        using var factory = new StockPilotApiFactory();
        using var client = factory.CreateClient();
        var unknown = await client.PostAsJsonAsync("/api/auth/resend-confirmation", new { email = "missing@example.test" });
        Assert.Equal(HttpStatusCode.OK, unknown.StatusCode);
        var email = $"confirmed-{Guid.NewGuid():N}@example.test";
        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsJsonAsync("/api/auth/register", new { email, password = "Customer123" })).StatusCode);
        var token = await GetOutboxTokenAsync(factory, email, "Confirm your StockPilot account");
        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsJsonAsync("/api/auth/confirm-email", new { email, token })).StatusCode);

        var resend = await client.PostAsJsonAsync("/api/auth/resend-confirmation", new { email });
        Assert.Equal(HttpStatusCode.OK, resend.StatusCode);
        Assert.Contains("If an unconfirmed account exists", await resend.Content.ReadAsStringAsync());
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        Assert.Equal(1, await database.EmailOutbox.CountAsync(message => message.Recipient == email));
    }

    private static async Task<string> GetOutboxTokenAsync(StockPilotApiFactory factory, string email, string subject)
    {
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var body = await database.EmailOutbox.Where(message => message.Recipient == email && message.Subject == subject)
            .OrderByDescending(message => message.Id).Select(message => message.Body).FirstAsync();
        var link = body.Split('\n', StringSplitOptions.RemoveEmptyEntries).Last();
        var uri = new Uri(link);
        foreach (var part in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = part.Split('=', 2);
            if (Uri.UnescapeDataString(pair[0]) == "token") return Uri.UnescapeDataString(pair[1]);
        }
        throw new InvalidOperationException("The email link did not contain a token.");
    }
}
