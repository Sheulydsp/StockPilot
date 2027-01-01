using StockPilot.Domain.Sales;

namespace StockPilot.Application.Shipping;

public sealed class ShippingService(
    IShippingRepository repository) : IShippingService
{
    public async Task<ShippingRatesDto> GetAsync(
        CancellationToken token)
    {
        var rates = await repository.GetShippingRatesAsync(token)
            ?? throw new InvalidOperationException(
                "Shipping settings are unavailable.");

        return ToDto(rates);
    }

    public async Task<ShippingRatesDto> UpdateAsync(
        UpdateShippingRatesCommand command,
        CancellationToken token)
    {
        // Validate business rules
        ShippingRates.ValidateAmounts(
            command.Standard,
            command.Express,
            command.FreeFrom);

        // Persist validated settings
        var rates = await repository.SaveRatesAsync(
            command,
            token);

        return ToDto(rates);
    }

    private static ShippingRatesDto ToDto(
        ShippingRates rates)
    {
        return new ShippingRatesDto(
            rates.Id,
            rates.Standard,
            rates.Express,
            rates.FreeFrom);
    }
}