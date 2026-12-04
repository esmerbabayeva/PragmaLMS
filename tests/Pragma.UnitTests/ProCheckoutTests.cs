using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Subscription;
using Pragma.Application.Validators.Subscription;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Identity;
using Pragma.Infrastructure.Payments;
using Pragma.Infrastructure.Persistence;
using Pragma.Infrastructure.Services;

namespace Pragma.UnitTests;

public class ProCheckoutTests
{
    private const string SuccessCard = "4242 4242 4242 4242";
    private const string ThreeDsCard = "4000 0000 0000 3220";
    private const string DeclinedCard = "4000 0000 0000 0002";
    private const string InsufficientCard = "4000 0000 0000 9995";

    private sealed class ManualClock(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = start;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static readonly DateTimeOffset T0 = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);

    private sealed record Sut(ProCheckoutService Service, AppDbContext Db, ManualClock Clock, ApplicationUser User);

    private static async Task<Sut> CreateAsync(bool isPro = false, DateTime? proExpires = null)
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"ProCheckout_{Guid.NewGuid()}").Options);
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = "student@pragma.az",
            UserName = "student@pragma.az",
            FirstName = "Test",
            LastName = "Student",
            IsPro = isPro,
            ProExpiresAtUtc = proExpires
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var clock = new ManualClock(T0);
        var service = new ProCheckoutService(
            db,
            new SandboxPaymentGateway(),
            new Mock<IAuditLogService>().Object,
            new QuestPdfReceiptGenerator(),
            new CreateCheckoutRequestValidator(),
            new PayWithCardRequestValidator(clock),
            new ConfirmThreeDsRequestValidator(),
            clock,
            NullLogger<ProCheckoutService>.Instance);
        return new Sut(service, db, clock, user);
    }

    private static PayWithCardRequest Card(string number, string cvc = "123", int expMonth = 12, int expYear = 2028) =>
        new(number, expMonth, expYear, cvc, "Test Student");

    [Theory]
    [InlineData("4242 4242 4242 4242", true)]
    [InlineData("4242-4242-4242-4241", false)]
    [InlineData("5555555555554444", true)]
    [InlineData("1234", false)]
    public void CardNumber_Luhn(string number, bool valid) =>
        Assert.Equal(valid, CardNumber.PassesLuhn(CardNumber.Normalize(number)));

    [Theory]
    [InlineData("4242424242424242", "Visa")]
    [InlineData("5555555555554444", "Mastercard")]
    [InlineData("2223003122003222", "Mastercard")]
    [InlineData("6011111111111117", "Card")]
    public void CardNumber_DetectsBrand(string digits, string brand) =>
        Assert.Equal(brand, CardNumber.DetectBrand(digits));

    [Fact]
    public void PlanCatalog_YearlyIsCheaperPerMonth()
    {
        Assert.Equal(19.90m, ProPlanCatalog.Monthly.Price);
        Assert.Equal(179.00m, ProPlanCatalog.Yearly.Price);
        Assert.Equal(0, ProPlanCatalog.SavingsPercent(ProPlanCatalog.Monthly));
        Assert.Equal(25, ProPlanCatalog.SavingsPercent(ProPlanCatalog.Yearly));
        Assert.True(ProPlanCatalog.MonthlyEquivalent(ProPlanCatalog.Yearly) < ProPlanCatalog.Monthly.Price);
    }

    [Fact]
    public void CardValidator_RejectsExpiredCardBadCvcAndInvalidNumber()
    {
        var validator = new PayWithCardRequestValidator(new ManualClock(T0));

        Assert.True(validator.Validate(Card(SuccessCard)).IsValid);
        Assert.True(validator.Validate(Card(SuccessCard, expMonth: 12, expYear: 2026)).IsValid);
        Assert.False(validator.Validate(Card(SuccessCard, expMonth: 11, expYear: 2026)).IsValid);
        Assert.False(validator.Validate(Card(SuccessCard, cvc: "12")).IsValid);
        Assert.False(validator.Validate(Card("4242 4242 4242 4241")).IsValid);
        Assert.False(validator.Validate(Card(SuccessCard) with { HolderName = "" }).IsValid);
    }

    [Theory]
    [InlineData("monthly", true)]
    [InlineData("Yearly", true)]
    [InlineData("lifetime", false)]
    [InlineData("1", false)]
    [InlineData("", false)]
    public void CheckoutValidator_AcceptsOnlyKnownPlans(string plan, bool valid) =>
        Assert.Equal(valid, new CreateCheckoutRequestValidator().Validate(new CreateCheckoutRequest(plan)).IsValid);

    [Fact]
    public async Task Gateway_RejectsNonTestCards()
    {
        var result = await new SandboxPaymentGateway().ChargeAsync(
            new CardDetails("4111111111111111", 12, 2030, "123", "X"), 19.90m, "AZN");

        Assert.Equal(GatewayOutcome.Declined, result.Outcome);
        Assert.Equal("test_card_required", result.DeclineCode);
        Assert.Equal("1111", result.CardLast4);
    }

    [Fact]
    public async Task Checkout_DoesNotGrantPro_AndIsReusedForSamePlan()
    {
        var sut = await CreateAsync();

        var first = await sut.Service.CreateCheckoutAsync(sut.User.Id, new CreateCheckoutRequest("monthly"));
        var second = await sut.Service.CreateCheckoutAsync(sut.User.Id, new CreateCheckoutRequest("monthly"));

        Assert.True(first.IsSuccess);
        Assert.Equal("Pending", first.Value.Status);
        Assert.Equal(19.90m, first.Value.Amount);
        Assert.Equal(first.Value.PaymentId, second.Value.PaymentId);
        Assert.False(sut.User.IsProActive);
    }

    [Fact]
    public async Task Pay_WithSuccessCard_GrantsThirtyDaysAndReceipt()
    {
        var sut = await CreateAsync();
        var checkout = await sut.Service.CreateCheckoutAsync(sut.User.Id, new CreateCheckoutRequest("monthly"));

        var paid = await sut.Service.PayAsync(sut.User.Id, checkout.Value.PaymentId, Card(SuccessCard));

        Assert.True(paid.IsSuccess);
        Assert.Equal("Succeeded", paid.Value.Status);
        Assert.Equal("Visa", paid.Value.CardBrand);
        Assert.Equal("4242", paid.Value.CardLast4);
        Assert.StartsWith("PRG-20261203-", paid.Value.ReceiptNumber);
        Assert.True(sut.User.IsProActive);
        Assert.True(sut.User.AutoRenew);
        Assert.Equal(T0.UtcDateTime.AddDays(30), sut.User.ProExpiresAtUtc);
        Assert.Equal(30, paid.Value.Subscription!.DaysRemaining);
    }

    [Fact]
    public async Task Pay_YearlyWhileProActive_ExtendsFromCurrentExpiry()
    {
        var existingExpiry = T0.UtcDateTime.AddDays(10);
        var sut = await CreateAsync(isPro: true, proExpires: existingExpiry);
        var checkout = await sut.Service.CreateCheckoutAsync(sut.User.Id, new CreateCheckoutRequest("yearly"));

        var paid = await sut.Service.PayAsync(sut.User.Id, checkout.Value.PaymentId, Card(SuccessCard));

        Assert.True(paid.IsSuccess);
        Assert.Equal(existingExpiry.AddDays(365), sut.User.ProExpiresAtUtc);
    }

    [Fact]
    public async Task Pay_AlreadyPaidCheckout_IsRejected()
    {
        var sut = await CreateAsync();
        var checkout = await sut.Service.CreateCheckoutAsync(sut.User.Id, new CreateCheckoutRequest("monthly"));
        await sut.Service.PayAsync(sut.User.Id, checkout.Value.PaymentId, Card(SuccessCard));

        var again = await sut.Service.PayAsync(sut.User.Id, checkout.Value.PaymentId, Card(SuccessCard));

        Assert.Equal("Payment.AlreadyPaid", again.Error.Code);
        Assert.Equal(T0.UtcDateTime.AddDays(30), sut.User.ProExpiresAtUtc);
    }

    [Theory]
    [InlineData(DeclinedCard, "card_declined")]
    [InlineData(InsufficientCard, "insufficient_funds")]
    public async Task Pay_WithDeclinedCard_Returns402AndKeepsUserFree(string card, string declineCode)
    {
        var sut = await CreateAsync();
        var checkout = await sut.Service.CreateCheckoutAsync(sut.User.Id, new CreateCheckoutRequest("monthly"));

        var result = await sut.Service.PayAsync(sut.User.Id, checkout.Value.PaymentId, Card(card));

        Assert.True(result.IsFailure);
        Assert.Equal(ErrorType.PaymentRequired, result.Error.Type);
        Assert.Equal(declineCode, result.Error.Metadata["declineCode"]);
        Assert.Equal(4, result.Error.Metadata["remainingAttempts"]);
        Assert.False(sut.User.IsProActive);

        var retry = await sut.Service.PayAsync(sut.User.Id, checkout.Value.PaymentId, Card(SuccessCard));
        Assert.True(retry.IsSuccess);
        Assert.True(sut.User.IsProActive);
    }

    [Fact]
    public async Task Pay_AfterFiveDeclines_BlocksFurtherAttempts()
    {
        var sut = await CreateAsync();
        var checkout = await sut.Service.CreateCheckoutAsync(sut.User.Id, new CreateCheckoutRequest("monthly"));
        for (var i = 0; i < 5; i++)
            await sut.Service.PayAsync(sut.User.Id, checkout.Value.PaymentId, Card(DeclinedCard));

        var blocked = await sut.Service.PayAsync(sut.User.Id, checkout.Value.PaymentId, Card(SuccessCard));

        Assert.Equal("Payment.TooManyAttempts", blocked.Error.Code);
        Assert.False(sut.User.IsProActive);
    }

    [Fact]
    public async Task Pay_AfterCheckoutExpires_MarksExpired()
    {
        var sut = await CreateAsync();
        var checkout = await sut.Service.CreateCheckoutAsync(sut.User.Id, new CreateCheckoutRequest("monthly"));
        sut.Clock.Now = T0.AddMinutes(31);

        var result = await sut.Service.PayAsync(sut.User.Id, checkout.Value.PaymentId, Card(SuccessCard));

        Assert.Equal("Payment.Expired", result.Error.Code);
        Assert.Equal(PaymentStatus.Expired, (await sut.Db.ProPayments.SingleAsync()).Status);
        Assert.False(sut.User.IsProActive);
    }

    [Fact]
    public async Task Pay_OtherUsersCheckout_IsNotFound()
    {
        var sut = await CreateAsync();
        var checkout = await sut.Service.CreateCheckoutAsync(sut.User.Id, new CreateCheckoutRequest("monthly"));

        var result = await sut.Service.PayAsync(Guid.NewGuid(), checkout.Value.PaymentId, Card(SuccessCard));

        Assert.Equal(ErrorType.NotFound, result.Error.Type);
    }

    [Fact]
    public async Task ThreeDs_CorrectCode_CompletesPayment()
    {
        var sut = await CreateAsync();
        var checkout = await sut.Service.CreateCheckoutAsync(sut.User.Id, new CreateCheckoutRequest("monthly"));

        var pending = await sut.Service.PayAsync(sut.User.Id, checkout.Value.PaymentId, Card(ThreeDsCard));
        Assert.Equal("RequiresAction", pending.Value.Status);
        Assert.False(sut.User.IsProActive);

        var wrong = await sut.Service.ConfirmThreeDsAsync(sut.User.Id, checkout.Value.PaymentId, new ConfirmThreeDsRequest("000000"));
        Assert.Equal("Payment.ThreeDsInvalid", wrong.Error.Code);

        var confirmed = await sut.Service.ConfirmThreeDsAsync(sut.User.Id, checkout.Value.PaymentId, new ConfirmThreeDsRequest(SandboxPaymentGateway.ThreeDsCode));
        Assert.True(confirmed.IsSuccess);
        Assert.Equal("Succeeded", confirmed.Value.Status);
        Assert.True(sut.User.IsProActive);
    }

    [Fact]
    public async Task ThreeDs_ThreeWrongCodes_FailsPayment()
    {
        var sut = await CreateAsync();
        var checkout = await sut.Service.CreateCheckoutAsync(sut.User.Id, new CreateCheckoutRequest("monthly"));
        await sut.Service.PayAsync(sut.User.Id, checkout.Value.PaymentId, Card(ThreeDsCard));

        Result<CheckoutDto> last = null!;
        for (var i = 0; i < 3; i++)
            last = await sut.Service.ConfirmThreeDsAsync(sut.User.Id, checkout.Value.PaymentId, new ConfirmThreeDsRequest("111111"));

        Assert.Equal(ErrorType.PaymentRequired, last.Error.Type);
        Assert.Equal("authentication_failed", last.Error.Metadata["declineCode"]);
        Assert.Equal(PaymentStatus.Failed, (await sut.Db.ProPayments.SingleAsync()).Status);
        Assert.False(sut.User.IsProActive);
    }

    [Fact]
    public async Task Receipt_IsPdfForPaidPayment_AndMissingForDeclinedOrForeign()
    {
        var sut = await CreateAsync();
        var declined = await sut.Service.CreateCheckoutAsync(sut.User.Id, new CreateCheckoutRequest("monthly"));
        await sut.Service.PayAsync(sut.User.Id, declined.Value.PaymentId, Card(DeclinedCard));
        var paid = await sut.Service.CreateCheckoutAsync(sut.User.Id, new CreateCheckoutRequest("yearly"));
        var receiptNo = (await sut.Service.PayAsync(sut.User.Id, paid.Value.PaymentId, Card(SuccessCard))).Value.ReceiptNumber;

        var pdf = await sut.Service.GetReceiptPdfAsync(sut.User.Id, paid.Value.PaymentId);

        Assert.True(pdf.IsSuccess);
        Assert.Equal("application/pdf", pdf.Value.ContentType);
        Assert.Equal($"Pragma_Qebz_{receiptNo}.pdf", pdf.Value.FileName);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf.Value.Content, 0, 4));
        Assert.Equal(ErrorType.NotFound, (await sut.Service.GetReceiptPdfAsync(sut.User.Id, declined.Value.PaymentId)).Error.Type);
        Assert.Equal(ErrorType.NotFound, (await sut.Service.GetReceiptPdfAsync(Guid.NewGuid(), paid.Value.PaymentId)).Error.Type);
    }

    [Theory]
    [InlineData(5, false)]
    [InlineData(2, true)]
    [InlineData(-1, false)]
    public async Task ExpiryReminder_SentOnlyInsideThreeDayWindow(int daysLeft, bool expected)
    {
        var sut = await CreateAsync();
        var notifications = new Mock<INotificationService>();
        var reminder = new ProExpiryReminder(sut.Db, notifications.Object, sut.Clock);

        await reminder.RemindIfDueAsync(sut.User.Id, T0.UtcDateTime.AddDays(daysLeft));

        notifications.Verify(n => n.CreateNotificationAsync(
            It.Is<Pragma.Application.DTOs.Notifications.CreateNotificationDto>(d => d.UserId == sut.User.Id && d.Title == ProExpiryReminder.Title),
            It.IsAny<CancellationToken>()), expected ? Times.Once() : Times.Never());
    }

    [Fact]
    public async Task ExpiryReminder_IsNotDuplicated()
    {
        var sut = await CreateAsync();
        sut.Db.Notifications.Add(new Pragma.Domain.Entities.Notification { UserId = sut.User.Id, Title = ProExpiryReminder.Title, Message = "x" });
        await sut.Db.SaveChangesAsync();
        var notifications = new Mock<INotificationService>();
        var reminder = new ProExpiryReminder(sut.Db, notifications.Object, new ManualClock(DateTimeOffset.UtcNow));

        await reminder.RemindIfDueAsync(sut.User.Id, DateTime.UtcNow.AddDays(2));

        notifications.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task History_ListsOnlyAttemptedPayments_NewestFirst_WithoutCardNumber()
    {
        var sut = await CreateAsync();
        var first = await sut.Service.CreateCheckoutAsync(sut.User.Id, new CreateCheckoutRequest("monthly"));
        await sut.Service.PayAsync(sut.User.Id, first.Value.PaymentId, Card(DeclinedCard));
        sut.Clock.Now = T0.AddMinutes(1);
        var second = await sut.Service.CreateCheckoutAsync(sut.User.Id, new CreateCheckoutRequest("yearly"));
        await sut.Service.PayAsync(sut.User.Id, second.Value.PaymentId, Card(SuccessCard));
        await sut.Service.CreateCheckoutAsync(sut.User.Id, new CreateCheckoutRequest("monthly"));

        var history = await sut.Service.GetHistoryAsync(sut.User.Id, new PagedQuery(1, 10));

        Assert.Equal(2, history.TotalCount);
        Assert.Equal(new[] { "Succeeded", "Failed" }, history.Items.Select(i => i.Status));
        Assert.All(history.Items, i => Assert.Equal("4242".Length, i.CardLast4!.Length));
    }
}
