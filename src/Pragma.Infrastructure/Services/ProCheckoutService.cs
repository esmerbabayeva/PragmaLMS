using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Subscription;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Identity;
using Pragma.Infrastructure.Persistence;

namespace Pragma.Infrastructure.Services;

public sealed class ProCheckoutService : IProCheckoutService
{
    public static readonly TimeSpan CheckoutLifetime = TimeSpan.FromMinutes(30);

    private readonly AppDbContext _db;
    private readonly IPaymentGateway _gateway;
    private readonly IAuditLogService _audit;
    private readonly IReceiptPdfGenerator _receipts;
    private readonly IValidator<CreateCheckoutRequest> _checkoutValidator;
    private readonly IValidator<PayWithCardRequest> _cardValidator;
    private readonly IValidator<ConfirmThreeDsRequest> _threeDsValidator;
    private readonly TimeProvider _time;
    private readonly ILogger<ProCheckoutService> _logger;

    public ProCheckoutService(
        AppDbContext db,
        IPaymentGateway gateway,
        IAuditLogService audit,
        IReceiptPdfGenerator receipts,
        IValidator<CreateCheckoutRequest> checkoutValidator,
        IValidator<PayWithCardRequest> cardValidator,
        IValidator<ConfirmThreeDsRequest> threeDsValidator,
        TimeProvider time,
        ILogger<ProCheckoutService> logger)
    {
        _db = db;
        _gateway = gateway;
        _audit = audit;
        _receipts = receipts;
        _checkoutValidator = checkoutValidator;
        _cardValidator = cardValidator;
        _threeDsValidator = threeDsValidator;
        _time = time;
        _logger = logger;
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    public IReadOnlyList<ProPlanDto> GetPlans() =>
        ProPlanCatalog.All
            .Select(p => new ProPlanDto(p.Code, p.Price, p.Currency, p.DurationDays,
                ProPlanCatalog.MonthlyEquivalent(p), ProPlanCatalog.SavingsPercent(p)))
            .ToList();

    public async Task<Result<CheckoutDto>> CreateCheckoutAsync(Guid userId, CreateCheckoutRequest request, CancellationToken ct = default)
    {
        var validation = await _checkoutValidator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationFailure(validation);

        var user = await FindUserAsync(userId, ct);
        if (user is null)
            return Result<CheckoutDto>.Failure(Error.NotFound("User.NotFound", "İstifadəçi tapılmadı."));

        var plan = ProPlanCatalog.Get(Enum.Parse<ProPlan>(request.Plan, ignoreCase: true));
        var now = Now;

        var reusable = await _db.ProPayments
            .Where(p => p.UserId == userId && p.Plan == plan.Plan && p.Status == PaymentStatus.Pending && p.ExpiresAtUtc > now)
            .OrderByDescending(p => p.CreatedAtUtc)
            .FirstOrDefaultAsync(ct);
        if (reusable is not null)
            return Result<CheckoutDto>.Success(ToDto(reusable, null));

        var payment = new ProPayment
        {
            UserId = userId,
            Plan = plan.Plan,
            Amount = plan.Price,
            Currency = plan.Currency,
            DurationDays = plan.DurationDays,
            Status = PaymentStatus.Pending,
            ExpiresAtUtc = now.Add(CheckoutLifetime)
        };
        _db.ProPayments.Add(payment);
        await _db.SaveChangesAsync(ct);

        _logger.LogInformation("Pro checkout {PaymentId} created for user {UserId}, plan {Plan}", payment.Id, userId, plan.Code);
        return Result<CheckoutDto>.Success(ToDto(payment, null));
    }

    public async Task<Result<CheckoutDto>> GetCheckoutAsync(Guid userId, Guid paymentId, CancellationToken ct = default)
    {
        var payment = await _db.ProPayments.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == paymentId && p.UserId == userId, ct);
        return payment is null
            ? PaymentNotFound()
            : Result<CheckoutDto>.Success(ToDto(payment, null));
    }

    public async Task<Result<CheckoutDto>> PayAsync(Guid userId, Guid paymentId, PayWithCardRequest request, CancellationToken ct = default)
    {
        var validation = await _cardValidator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationFailure(validation);

        var payment = await _db.ProPayments.FirstOrDefaultAsync(p => p.Id == paymentId && p.UserId == userId, ct);
        if (payment is null)
            return PaymentNotFound();

        var stateError = await EnsureCardPaymentAllowedAsync(payment, ct);
        if (stateError is not null)
            return Result<CheckoutDto>.Failure(stateError);

        payment.CardAttempts++;
        var card = new CardDetails(request.CardNumber, request.ExpMonth, request.ExpYear, request.Cvc, request.HolderName.Trim());
        var charge = await _gateway.ChargeAsync(card, payment.Amount, payment.Currency, ct);
        payment.CardBrand = charge.CardBrand;
        payment.CardLast4 = charge.CardLast4;

        return charge.Outcome switch
        {
            GatewayOutcome.Approved => await CompleteAsync(payment, ct),
            GatewayOutcome.RequiresThreeDs => await RequireThreeDsAsync(payment, ct),
            _ => await DeclineAsync(payment, charge.DeclineCode ?? "card_declined", charge.DeclineMessage ?? "Ödəniş rədd edildi.", ct)
        };
    }

    public async Task<Result<CheckoutDto>> ConfirmThreeDsAsync(Guid userId, Guid paymentId, ConfirmThreeDsRequest request, CancellationToken ct = default)
    {
        var validation = await _threeDsValidator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationFailure(validation);

        var payment = await _db.ProPayments.FirstOrDefaultAsync(p => p.Id == paymentId && p.UserId == userId, ct);
        if (payment is null)
            return PaymentNotFound();

        if (payment.Status != PaymentStatus.RequiresAction)
            return Result<CheckoutDto>.Failure(Error.Conflict("Payment.NoThreeDsPending", "Bu ödəniş üçün bank təsdiqi gözlənilmir."));

        if (await ExpireIfStaleAsync(payment, ct))
            return Result<CheckoutDto>.Failure(Error.Conflict("Payment.Expired", "Ödəniş sessiyasının vaxtı bitib. Yenidən başlayın."));

        payment.ThreeDsAttempts++;
        if (await _gateway.VerifyThreeDsAsync(request.Code, ct))
            return await CompleteAsync(payment, ct);

        if (payment.ThreeDsAttempts >= ProPayment.MaxThreeDsAttempts)
            return await DeclineAsync(payment, "authentication_failed", "Bank təsdiqi uğursuz oldu. Başqa kartla yenidən cəhd edin.", ct);

        await SaveAsync(ct);
        var remaining = ProPayment.MaxThreeDsAttempts - payment.ThreeDsAttempts;
        return Result<CheckoutDto>.Failure(
            Error.Validation("Payment.ThreeDsInvalid", $"Təsdiq kodu yanlışdır. Qalan cəhd: {remaining}.")
                .WithMetadata("remainingAttempts", remaining));
    }

    public async Task<PagedResult<PaymentHistoryItemDto>> GetHistoryAsync(Guid userId, PagedQuery query, CancellationToken ct = default)
    {
        var page = query.SafePageNumber;
        var size = query.SafePageSize;

        var source = _db.ProPayments.AsNoTracking()
            .Where(p => p.UserId == userId && (p.Status == PaymentStatus.Succeeded || p.Status == PaymentStatus.Failed));

        var total = await source.CountAsync(ct);
        var rows = await source
            .OrderByDescending(p => p.CreatedAtUtc)
            .Skip((page - 1) * size)
            .Take(size)
            .Select(p => new { p.Id, p.Plan, p.Amount, p.Currency, p.Status, p.CardBrand, p.CardLast4, p.ReceiptNumber, p.CreatedAtUtc, p.PaidAtUtc, p.ProValidUntilUtc })
            .ToListAsync(ct);

        var items = rows
            .Select(p => new PaymentHistoryItemDto(p.Id, PlanCode(p.Plan), p.Amount, p.Currency, p.Status.ToString(),
                p.CardBrand, p.CardLast4, p.ReceiptNumber, p.CreatedAtUtc, p.PaidAtUtc, p.ProValidUntilUtc))
            .ToList();

        return PagedResult<PaymentHistoryItemDto>.Create(items, total, page, size);
    }

    public async Task<Result<ReceiptFileResult>> GetReceiptPdfAsync(Guid userId, Guid paymentId, CancellationToken ct = default)
    {
        var row = await _db.ProPayments.AsNoTracking()
            .Where(p => p.Id == paymentId && p.UserId == userId && p.Status == PaymentStatus.Succeeded)
            .Join(_db.Users, p => p.UserId, u => u.Id, (p, u) => new { Payment = p, u.FirstName, u.LastName, u.Email })
            .FirstOrDefaultAsync(ct);
        if (row is null)
            return Result<ReceiptFileResult>.Failure(Error.NotFound("Payment.ReceiptNotFound", "Qəbz tapılmadı."));

        var p = row.Payment;
        var model = new ReceiptRenderModel(
            p.ReceiptNumber!,
            $"{row.FirstName} {row.LastName}".Trim(),
            row.Email ?? string.Empty,
            p.Plan == ProPlan.Yearly ? "İllik / Yearly" : "Aylıq / Monthly",
            p.DurationDays,
            p.Amount,
            p.Currency,
            p.CardBrand ?? "Card",
            p.CardLast4 ?? "----",
            p.Provider,
            p.PaidAtUtc!.Value,
            p.ProValidUntilUtc!.Value);

        return Result<ReceiptFileResult>.Success(
            new ReceiptFileResult(_receipts.GeneratePdf(model), "application/pdf", $"Pragma_Qebz_{p.ReceiptNumber}.pdf"));
    }

    private async Task<Error?> EnsureCardPaymentAllowedAsync(ProPayment payment, CancellationToken ct)
    {
        if (payment.Status == PaymentStatus.Succeeded)
            return Error.Conflict("Payment.AlreadyPaid", "Bu ödəniş artıq tamamlanıb.");
        if (payment.Status == PaymentStatus.RequiresAction)
            return Error.Conflict("Payment.ThreeDsPending", "Ödəniş bank təsdiqini gözləyir.");
        if (payment.Status == PaymentStatus.Expired || await ExpireIfStaleAsync(payment, ct))
            return Error.Conflict("Payment.Expired", "Ödəniş sessiyasının vaxtı bitib. Yenidən başlayın.");
        if (payment.CardAttempts >= ProPayment.MaxCardAttempts)
            return Error.TooManyRequests("Payment.TooManyAttempts", "Cəhd limiti bitdi. Yeni ödəniş sessiyası başladın.");
        return null;
    }

    private async Task<bool> ExpireIfStaleAsync(ProPayment payment, CancellationToken ct)
    {
        if (payment.ExpiresAtUtc > Now)
            return false;

        payment.Status = PaymentStatus.Expired;
        await SaveAsync(ct);
        return true;
    }

    private async Task<Result<CheckoutDto>> CompleteAsync(ProPayment payment, CancellationToken ct)
    {
        var user = await FindUserAsync(payment.UserId, ct);
        if (user is null)
            return Result<CheckoutDto>.Failure(Error.NotFound("User.NotFound", "İstifadəçi tapılmadı."));

        var now = Now;
        payment.ProValidUntilUtc = user.ExtendPro(payment.DurationDays, now);
        payment.Status = PaymentStatus.Succeeded;
        payment.PaidAtUtc = now;
        payment.FailureCode = null;
        payment.FailureMessage = null;
        payment.ReceiptNumber = $"PRG-{now:yyyyMMdd}-{payment.Id.ToString("N")[..8].ToUpperInvariant()}";

        var saveError = await SaveAsync(ct);
        if (saveError is not null)
            return Result<CheckoutDto>.Failure(saveError);

        await _audit.LogAsync(
            userId: user.Id,
            userEmail: user.Email,
            action: "Subscription.Purchase",
            entityName: nameof(ProPayment),
            entityId: payment.Id.ToString(),
            details: $"Pro ({PlanCode(payment.Plan)}) alındı: {payment.Amount} {payment.Currency}, {payment.CardBrand} •••• {payment.CardLast4}, qəbz {payment.ReceiptNumber}",
            cancellationToken: ct);

        _logger.LogInformation("Pro payment {PaymentId} succeeded, receipt {ReceiptNumber}", payment.Id, payment.ReceiptNumber);
        return Result<CheckoutDto>.Success(ToDto(payment, BuildStatus(user, now)));
    }

    private async Task<Result<CheckoutDto>> RequireThreeDsAsync(ProPayment payment, CancellationToken ct)
    {
        payment.Status = PaymentStatus.RequiresAction;
        payment.ThreeDsAttempts = 0;
        payment.FailureCode = null;
        payment.FailureMessage = null;

        var saveError = await SaveAsync(ct);
        return saveError is null
            ? Result<CheckoutDto>.Success(ToDto(payment, null))
            : Result<CheckoutDto>.Failure(saveError);
    }

    private async Task<Result<CheckoutDto>> DeclineAsync(ProPayment payment, string code, string message, CancellationToken ct)
    {
        payment.Status = PaymentStatus.Failed;
        payment.FailureCode = code;
        payment.FailureMessage = message;

        var saveError = await SaveAsync(ct);
        if (saveError is not null)
            return Result<CheckoutDto>.Failure(saveError);

        _logger.LogInformation("Pro payment {PaymentId} declined with {DeclineCode}", payment.Id, code);
        var remaining = RemainingAttempts(payment);
        return Result<CheckoutDto>.Failure(
            Error.PaymentRequired("Payment.Declined", message)
                .WithMetadata("declineCode", code)
                .WithMetadata("remainingAttempts", remaining));
    }

    private async Task<Error?> SaveAsync(CancellationToken ct)
    {
        try
        {
            await _db.SaveChangesAsync(ct);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return Error.Conflict("Payment.ConcurrentUpdate", "Ödəniş artıq emal olunur. Səhifəni yeniləyin.");
        }
    }

    private Task<ApplicationUser?> FindUserAsync(Guid userId, CancellationToken ct) =>
        _db.Users.FirstOrDefaultAsync(u => u.Id == userId && !u.IsDeleted, ct);

    private static SubscriptionStatusDto BuildStatus(ApplicationUser user, DateTime now)
    {
        var expires = user.ProExpiresAtUtc!.Value;
        var days = Math.Max(0, (int)Math.Ceiling((expires - now).TotalDays));
        return new SubscriptionStatusDto(true, expires, days, "Pragma LMS Pro", user.AutoRenew);
    }

    private static int RemainingAttempts(ProPayment payment) =>
        Math.Max(0, ProPayment.MaxCardAttempts - payment.CardAttempts);

    private static string PlanCode(ProPlan plan) => ProPlanCatalog.Get(plan).Code;

    private static CheckoutDto ToDto(ProPayment p, SubscriptionStatusDto? subscription) => new(
        p.Id, PlanCode(p.Plan), p.Amount, p.Currency, p.DurationDays, p.Status.ToString(), p.ExpiresAtUtc,
        p.CardBrand, p.CardLast4, p.FailureCode, p.FailureMessage, RemainingAttempts(p),
        p.ReceiptNumber, p.PaidAtUtc, subscription);

    private static Result<CheckoutDto> PaymentNotFound() =>
        Result<CheckoutDto>.Failure(Error.NotFound("Payment.NotFound", "Ödəniş sessiyası tapılmadı."));

    private static Result<CheckoutDto> ValidationFailure(FluentValidation.Results.ValidationResult validation) =>
        Result<CheckoutDto>.Failure(Error.Validation("Payment.Validation",
            string.Join("; ", validation.Errors.Select(e => e.ErrorMessage))));
}
