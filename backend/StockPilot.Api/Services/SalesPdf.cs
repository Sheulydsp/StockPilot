using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using StockPilot.Domain.Sales;

namespace StockPilot.Api.Services;

public sealed class SalesPdf
{
    private const string Ink = "#18233C", Muted = "#546581", Purple = "#5145C9", Rule = "#DFE4ED";
    private static string Money(decimal value) => value.ToString("C2", CultureInfo.GetCultureInfo("en-US"));
    private static string Date(DateTime value) => value.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);
    private sealed record Row(string Sku, string Name, int Quantity, decimal Price)
    {
        public decimal Amount => Price * Quantity;
    }

    public byte[] Invoice(Sale sale) => Sheet(sale, null, sale.Items.OrderBy(l => l.Id)
        .Select(l => new Row(l.Sku, l.ProductName, l.Quantity, l.UnitPrice)).ToArray());

    public byte[] CreditNote(Sale sale, SaleReturn receipt)
    {
        var originals = sale.Items.ToDictionary(l => l.Id);
        var rows = receipt.Lines.OrderBy(l => l.SaleLineId).Select(l =>
        {
            var item = originals[l.SaleLineId];
            return new Row(item.Sku, item.ProductName, l.Quantity, l.UnitPrice);
        }).ToArray();
        return Sheet(sale, receipt, rows);
    }

    private static byte[] Sheet(Sale sale, SaleReturn? credit, Row[] rows)
    {
        var accent = credit == null ? Purple : "#087566";
        var number = credit == null ? $"INV-{sale.Id:D6}" : $"CN-{credit.Id:D6}";
        var title = credit == null ? "Invoice" : "Credit note";
        var order = sale.CustomerOrder;
        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(44);
            page.DefaultTextStyle(t => t.FontSize(10).FontColor(Ink));
            page.Header().PaddingBottom(25).Column(col =>
            {
                col.Item().Height(4).Background(accent);
                col.Item().PaddingTop(17).Row(row =>
                {
                    row.RelativeItem().Text("stockpilot.").Bold().FontSize(22).FontColor(Purple);
                    row.AutoItem().AlignRight().Text(title).Bold().FontSize(25);
                });
                col.Item().AlignRight().Text(number).SemiBold().FontColor(accent);
            });
            page.Content().Column(col =>
            {
                col.Item().Row(row =>
                {
                    row.RelativeItem().PaddingRight(24).Column(left =>
                    {
                        left.Item().Text("CUSTOMER").Bold().FontSize(9).FontColor(Muted);
                        left.Item().PaddingTop(7).Text(order?.RecipientName ?? "Walk-in customer").Bold().FontSize(12);
                        if (order != null)
                        {
                            left.Item().Text(order.AddressLine);
                            left.Item().Text($"{order.PostalCode} {order.City}");
                            left.Item().PaddingTop(4).Text(order.CustomerEmail).FontColor(Muted);
                        }
                    });
                    row.ConstantItem(245).Column(right =>
                    {
                        right.Item().Text("DOCUMENT DETAILS").Bold().FontSize(9).FontColor(Muted);
                        right.Item().PaddingTop(7).Text($"Issued    {Date(credit?.CreatedUtc ?? sale.CreatedUtc)}");
                        right.Item().Text($"Order     {sale.OrderNumber}");
                        if (credit != null)
                            right.Item().Text($"Original    {(order == null ? "Receipt" : "Invoice")} {(order == null ? "POS" : "INV")}-{sale.Id:D6}");
                    });
                });
                col.Item().PaddingTop(28).Table(table =>
                {
                    table.ColumnsDefinition(c => {
                        c.RelativeColumn(); c.ConstantColumn(54); c.ConstantColumn(105); c.ConstantColumn(110);
                    });
                    table.Header(h =>
                    {
                        foreach (var label in new[] { "PRODUCT", "QTY", "UNIT PRICE", "AMOUNT" })
                        {
                            var cell = h.Cell().Background(Ink).Padding(10);
                            (label == "PRODUCT" ? cell : cell.AlignRight()).Text(label).FontSize(9).SemiBold().FontColor(Colors.White);
                        }
                    });
                    foreach (var line in rows)
                    {
                        IContainer Cell() => table.Cell().BorderBottom(1).BorderColor(Rule).Padding(10);
                        Cell().Column(c =>
                        {
                            c.Item().Text(line.Name).SemiBold();
                            c.Item().PaddingTop(3).Text(line.Sku).FontSize(9).FontColor(Muted);
                        });
                        Cell().AlignRight().Text(line.Quantity.ToString());
                        Cell().AlignRight().Text(Money(line.Price));
                        Cell().AlignRight().Text(Money(line.Amount)).SemiBold();
                    }
                });
                col.Item().ShowEntire().PaddingTop(15).Column(summary =>
                {
                    if (credit == null && sale.CouponCode != null)
                        summary.Item().PaddingBottom(8).Text($"Subtotal {Money(sale.Total + sale.Discount)}    •    Coupon {sale.CouponCode}  −{Money(sale.Discount)} (included in item prices)");
                    if (credit == null && order?.ShippingMethod != null)
                        summary.Item().PaddingBottom(8).Text($"{order.ShippingMethod} shipping    {Money(order.ShippingFee)}");
                    summary.Item().Background(accent).Padding(15).Row(row =>
                    {
                        row.RelativeItem().AlignMiddle().Text(credit == null ? "Invoice total  /  USD" : "Credit amount  /  USD")
                            .Bold().FontColor(Colors.White).FontSize(12);
                        row.AutoItem().Text(Money(rows.Sum(l => l.Amount) + (credit == null ? order?.ShippingFee ?? 0m : 0m))).Bold().FontSize(18).FontColor(Colors.White);
                    });
                    summary.Item().PaddingTop(20).Text(credit == null
                        ? "Original order value. Any subsequent refunds are shown on separate credit notes."
                        : "This credit reduces the original sale by the amount shown. Check the order for refund status.").FontColor(Muted);
                });
            });
            page.Footer().BorderTop(1).BorderColor(Rule).PaddingTop(10).DefaultTextStyle(t => t.FontSize(9).FontColor(Muted)).Row(row =>
            {
                row.RelativeItem().Text($"StockPilot   /   {number}   /   All dates UTC");
                row.AutoItem().Text(t => { t.Span("Page "); t.CurrentPageNumber(); t.Span(" of "); t.TotalPages(); });
            });
        })).GeneratePdf();
    }

    public byte[] Receipt(Sale sale) => Document.Create(doc => doc.Page(page =>
    {
        page.ContinuousSize(80, Unit.Millimetre);
        page.Margin(5, Unit.Millimetre);
        page.DefaultTextStyle(t => t.FontSize(9));
        page.Content().Column(col =>
        {
            col.Item().AlignCenter().Text("stockpilot.").Bold().FontSize(18);
            col.Item().AlignCenter().Text($"SALES RECEIPT   /   POS-{sale.Id:D6}").Bold();
            col.Item().PaddingTop(8).AlignCenter().Text(sale.OrderNumber).FontSize(8);
            col.Item().AlignCenter().Text($"{Date(sale.CreatedUtc)}   {sale.CreatedUtc:HH:mm} UTC");
            col.Item().PaddingVertical(9).LineHorizontal(1);
            foreach (var line in sale.Items.OrderBy(l => l.Id))
            {
                col.Item().Text(line.ProductName).Bold();
                col.Item().Text(line.Sku).FontSize(8);
                col.Item().PaddingBottom(8).Row(row =>
                {
                    row.RelativeItem().Text($"{line.Quantity} × {Money(line.UnitPrice)}");
                    row.RelativeItem().AlignRight().Text(Money(line.UnitPrice * line.Quantity)).SemiBold();
                });
            }
            col.Item().BorderTop(1).PaddingVertical(8).Row(row =>
            {
                row.ConstantItem(68).Text("Total USD").Bold().FontSize(11);
                row.RelativeItem().AlignRight().Text(Money(sale.Total)).Bold().FontSize(12);
            });
            col.Item().PaddingTop(6).AlignCenter().Text("Thank you for shopping with us.").SemiBold();
            col.Item().AlignCenter().Text("Keep this receipt for returns.").FontSize(8);
        });
    })).GeneratePdf();
}
