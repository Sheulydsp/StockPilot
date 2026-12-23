namespace StockPilot.Domain.Purchasing;

public sealed class Supplier
{
    private Supplier() { }

    public Supplier(string name, string? email, string? phone)
    {
        Update(name, email, phone);
        CreatedUtc = DateTime.UtcNow;
        IsActive = true;
    }

    public void SetActive(bool active) => IsActive = active;

    public void Update(string name, string? email, string? phone)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Supplier name is required.", nameof(name));
        Name = name.Trim();
        Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
        Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
    }

    public int Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string? Email { get; private set; }
    public string? Phone { get; private set; }
    public bool IsActive { get; private set; }
    public DateTime CreatedUtc { get; private set; }
}
