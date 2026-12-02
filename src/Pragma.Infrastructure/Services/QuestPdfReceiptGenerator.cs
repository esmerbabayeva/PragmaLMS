using System.Globalization;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Pragma.Infrastructure.Services;

public sealed class QuestPdfReceiptGenerator : IReceiptPdfGenerator
{
    private static readonly TimeZoneInfo Baku = FinalDeadlineHelper.BakuTimeZone;
    private const string Ink = "#0F172A";
    private const string Muted = "#64748B";
    private const string Accent = "#D97706";

    static QuestPdfReceiptGenerator()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] GeneratePdf(ReceiptRenderModel model) =>
        Document.Create(container => container.Page(page =>
        {
            page.Size(PageSizes.A5);
            page.Margin(28);
            page.DefaultTextStyle(t => t.FontSize(9.5f).FontColor(Ink));
            page.Header().Element(h => Header(h, model));
            page.Content().PaddingVertical(16).Element(c => Body(c, model));
            page.Footer().AlignCenter().Text("Sandbox ödəniş · real pul çıxılmayıb / Test payment · no real money was charged")
                .FontSize(7.5f).Italic().FontColor(Muted);
        })).GeneratePdf();

    private static void Header(IContainer container, ReceiptRenderModel model) =>
        container.Column(col =>
        {
            col.Item().Row(row =>
            {
                row.RelativeItem().Column(c =>
                {
                    c.Item().Text("PRAGMA LMS").FontSize(15).Bold().LetterSpacing(0.1f);
                    c.Item().Text("Ödəniş qəbzi · Payment receipt").FontColor(Muted);
                });
                row.ConstantItem(90).AlignRight().AlignMiddle().Background(Color.FromHex("#DCFCE7")).PaddingVertical(4).PaddingHorizontal(8)
                    .AlignCenter().Text("ÖDƏNİLİB · PAID").FontSize(8).Bold().FontColor(Color.FromHex("#15803D"));
            });
            col.Item().PaddingTop(10).LineHorizontal(1.5f).LineColor(Accent);
        });

    private static void Body(IContainer container, ReceiptRenderModel model) =>
        container.Column(col =>
        {
            col.Spacing(5);
            Line(col, "Qəbz nömrəsi / Receipt no.", model.ReceiptNumber, bold: true);
            Line(col, "Tarix / Date", FormatBaku(model.PaidAtUtc));
            Line(col, "Müştəri / Customer", model.CustomerName);
            Line(col, "E-poçt / Email", model.CustomerEmail);

            col.Item().PaddingVertical(6).LineHorizontal(0.5f).LineColor(Colors.Grey.Lighten2);

            Line(col, "Məhsul / Item", $"Pragma LMS Pro · {model.PlanName}");
            Line(col, "Müddət / Period", $"{model.DurationDays} gün / days");
            Line(col, "Pro aktivdir / Active until", FormatBaku(model.ValidUntilUtc));
            Line(col, "Ödəniş üsulu / Payment method", $"{model.CardBrand} •••• {model.CardLast4}");
            Line(col, "Provayder / Provider", model.Provider);

            col.Item().PaddingTop(10).Background(Color.FromHex("#FFF7ED")).Padding(10).Row(row =>
            {
                row.RelativeItem().Text("Cəmi ödənilib / Total paid").Bold();
                row.AutoItem().Text($"{model.Amount.ToString("0.00", CultureInfo.InvariantCulture)} {model.Currency}").FontSize(13).Bold();
            });
        });

    private static void Line(ColumnDescriptor col, string label, string value, bool bold = false) =>
        col.Item().Row(row =>
        {
            row.RelativeItem().Text(label).FontColor(Muted);
            var text = row.RelativeItem().AlignRight().Text(value);
            if (bold) text.Bold();
        });

    private static string FormatBaku(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Baku).ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) + " (Bakı)";
}
