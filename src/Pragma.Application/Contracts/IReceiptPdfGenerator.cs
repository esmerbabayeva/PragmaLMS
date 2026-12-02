namespace Pragma.Application.Contracts;

public sealed record ReceiptRenderModel(
    string ReceiptNumber,
    string CustomerName,
    string CustomerEmail,
    string PlanName,
    int DurationDays,
    decimal Amount,
    string Currency,
    string CardBrand,
    string CardLast4,
    string Provider,
    DateTime PaidAtUtc,
    DateTime ValidUntilUtc);

public interface IReceiptPdfGenerator
{
    byte[] GeneratePdf(ReceiptRenderModel model);
}
