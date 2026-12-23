using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Options;

namespace StockPilot.Api.Services;

public sealed class EmailOptions
{
    public string From { get; set; } = "stockpilot@example.test";
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public string? Username { get; set; }
    public string? Password { get; set; }
    public bool EnableSsl { get; set; } = true;
}

public sealed class EmailSender(IOptions<EmailOptions> options, IWebHostEnvironment environment, ILogger<EmailSender> logger) : IEmailSender
{
    public async Task SendAsync(string recipient, string subject, string body, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.Host))
        {
            if (environment.IsDevelopment())
            {
                logger.LogInformation("Development email preview to {Recipient}: {Subject}\n{Body}", recipient, subject, body);
                return;
            }
            throw new InvalidOperationException("SMTP email settings are missing.");
        }

        using var client = new SmtpClient(settings.Host, settings.Port)
        {
            EnableSsl = settings.EnableSsl,
            Credentials = string.IsNullOrWhiteSpace(settings.Username)
                ? CredentialCache.DefaultNetworkCredentials
                : new NetworkCredential(settings.Username, settings.Password)
        };
        using var message = new MailMessage(settings.From, recipient, subject, body);
        await client.SendMailAsync(message, cancellationToken);
    }
}
