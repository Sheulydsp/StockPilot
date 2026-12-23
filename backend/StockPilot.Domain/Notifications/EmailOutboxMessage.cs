namespace StockPilot.Domain.Notifications;

public sealed class EmailOutboxMessage
{
    private EmailOutboxMessage() { }

    public EmailOutboxMessage(string recipient, string subject, string body)
    {
        Recipient = recipient;
        Subject = subject;
        Body = body;
        Status = "Pending";
        CreatedUtc = DateTime.UtcNow;
        NextAttemptUtc = CreatedUtc;
    }

    public long Id { get; private set; }
    public string Recipient { get; private set; } = string.Empty;
    public string Subject { get; private set; } = string.Empty;
    public string Body { get; private set; } = string.Empty;
    public string Status { get; private set; } = string.Empty;
    public int Attempts { get; private set; }
    public DateTime CreatedUtc { get; private set; }
    public DateTime NextAttemptUtc { get; private set; }
    public DateTime? SentUtc { get; private set; }
    public string? LastError { get; private set; }

    public void MarkSent()
    {
        Status = "Sent";
        SentUtc = DateTime.UtcNow;
        LastError = null;
    }

    public void MarkFailed(string error)
    {
        Attempts++;
        LastError = error[..Math.Min(error.Length, 500)];
        NextAttemptUtc = DateTime.UtcNow.AddSeconds(Math.Min(300, Math.Pow(2, Math.Min(Attempts, 8))));
    }
}
