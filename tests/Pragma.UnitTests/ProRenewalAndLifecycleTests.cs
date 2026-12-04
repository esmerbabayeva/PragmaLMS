using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Notifications;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Identity;
using Pragma.Infrastructure.Payments;
using Pragma.Infrastructure.Persistence;
using Pragma.Infrastructure.Services;

namespace Pragma.UnitTests;

public class ProRenewalAndLifecycleTests
{
    private sealed class ManualClock(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = start;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static readonly DateTimeOffset T0 = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);

    private static Mock<UserManager<ApplicationUser>> CreateMockUserManager(ApplicationUser user)
    {
        var store = new Mock<IUserStore<ApplicationUser>>();
        var manager = new Mock<UserManager<ApplicationUser>>(
            store.Object, null!, null!, null!, null!, null!, null!, null!, null!);
        manager.Setup(m => m.FindByIdAsync(user.Id.ToString())).ReturnsAsync(user);
        manager.Setup(m => m.UpdateAsync(user)).ReturnsAsync(IdentityResult.Success);
        return manager;
    }

    [Fact]
    public void IsProActive_DependsOnlyOnProExpiresAtUtc_NotLegacyIsPro()
    {
        var now = T0.UtcDateTime;

        var legacyFlagOnly = new ApplicationUser { IsPro = true, ProExpiresAtUtc = null };
        Assert.False(legacyFlagOnly.IsProActiveAt(now));

        var expiredLegacyFlag = new ApplicationUser { IsPro = true, ProExpiresAtUtc = now.AddSeconds(-1) };
        Assert.False(expiredLegacyFlag.IsProActiveAt(now));

        var activeWithoutLegacyFlag = new ApplicationUser { IsPro = false, ProExpiresAtUtc = now.AddDays(5) };
        Assert.True(activeWithoutLegacyFlag.IsProActiveAt(now));
    }

    [Fact]
    public void ExtendProMonths_ExtendsOnTopOfActiveExpiry_AndSetsAutoRenew()
    {
        var now = new DateTime(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc);
        var user = new ApplicationUser { ProExpiresAtUtc = now.AddDays(10), AutoRenew = false };

        var next = user.ExtendProMonths(1, now, enableAutoRenew: true);

        Assert.Equal(now.AddDays(10).AddMonths(1), next);
        Assert.Equal(next, user.ProExpiresAtUtc);
        Assert.True(user.AutoRenew);
        Assert.False(user.IsPro);
    }

    [Fact]
    public async Task CancelAndReactivate_WorkWithoutImmediateLossOrExtraPayment()
    {
        var clock = new ManualClock(T0);
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = "pro@pragma.edu.az",
            IsActive = true,
            ProExpiresAtUtc = T0.UtcDateTime.AddDays(15),
            AutoRenew = true
        };
        var userManager = CreateMockUserManager(user);
        var audit = new Mock<IAuditLogService>();
        var sut = new SubscriptionService(userManager.Object, audit.Object, expiryReminder: null, time: clock);

        var cancelled = await sut.CancelSubscriptionAsync(user.Id);
        Assert.True(cancelled.IsSuccess);
        Assert.True(cancelled.Value.IsPro);
        Assert.False(cancelled.Value.AutoRenew);
        Assert.Equal(T0.UtcDateTime.AddDays(15), cancelled.Value.ExpiresAtUtc);
        Assert.Contains("avtomatik yenilənmə söndürülüb", cancelled.Value.Message);

        var duplicateCancel = await sut.CancelSubscriptionAsync(user.Id);
        Assert.True(duplicateCancel.IsFailure);
        Assert.Equal("Subscription.AlreadyCancelled", duplicateCancel.Error.Code);

        var reactivated = await sut.ReactivateSubscriptionAsync(user.Id);
        Assert.True(reactivated.IsSuccess);
        Assert.True(reactivated.Value.IsPro);
        Assert.True(reactivated.Value.AutoRenew);

        // Once expired, reactivation is rejected and user transitions to Free
        clock.Now = T0.AddDays(16);
        var statusAfterExpiry = await sut.GetStatusAsync(user.Id);
        Assert.True(statusAfterExpiry.IsSuccess);
        Assert.False(statusAfterExpiry.Value.IsPro);
        Assert.Equal("Free", statusAfterExpiry.Value.PlanName);

        var expiredReactivate = await sut.ReactivateSubscriptionAsync(user.Id);
        Assert.True(expiredReactivate.IsFailure);
        Assert.Equal("Subscription.NotActive", expiredReactivate.Error.Code);
    }

    [Fact]
    public async Task ProRenewalService_RenewsOnlyAutoRenewDueUsers_AndSkipsCancelledUsers()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"ProRenewal_{Guid.NewGuid()}").Options);
        var clock = new ManualClock(T0);

        var dueAutoRenew = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = "renew@pragma.edu.az",
            UserName = "renew@pragma.edu.az",
            FirstName = "Renew",
            LastName = "User",
            IsActive = true,
            AutoRenew = true,
            ProExpiresAtUtc = T0.UtcDateTime.AddMinutes(-5)
        };
        var dueCancelled = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = "cancelled@pragma.edu.az",
            UserName = "cancelled@pragma.edu.az",
            FirstName = "Cancelled",
            LastName = "User",
            IsActive = true,
            AutoRenew = false,
            ProExpiresAtUtc = T0.UtcDateTime.AddMinutes(-5)
        };
        var notDueYet = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = "future@pragma.edu.az",
            UserName = "future@pragma.edu.az",
            FirstName = "Future",
            LastName = "User",
            IsActive = true,
            AutoRenew = true,
            ProExpiresAtUtc = T0.UtcDateTime.AddDays(5)
        };

        db.Users.AddRange(dueAutoRenew, dueCancelled, notDueYet);
        await db.SaveChangesAsync();

        var audit = new Mock<IAuditLogService>();
        var notifications = new Mock<INotificationService>();
        var sut = new ProRenewalService(
            db,
            new SandboxPaymentGateway(),
            audit.Object,
            clock,
            NullLogger<ProRenewalService>.Instance,
            notifications.Object);

        var summary = await sut.ProcessDueRenewalsAsync();

        Assert.Equal(1, summary.ProcessedCount);
        Assert.Equal(1, summary.RenewedCount);
        Assert.Equal(0, summary.FailedCount);

        Assert.True(dueAutoRenew.IsProActiveAt(clock.GetUtcNow().UtcDateTime));
        Assert.Equal(T0.UtcDateTime.AddMonths(1), dueAutoRenew.ProExpiresAtUtc);
        Assert.False(dueCancelled.IsProActiveAt(clock.GetUtcNow().UtcDateTime));
        Assert.Equal(T0.UtcDateTime.AddMinutes(-5), dueCancelled.ProExpiresAtUtc);
        Assert.Equal(T0.UtcDateTime.AddDays(5), notDueYet.ProExpiresAtUtc);

        var payment = await db.ProPayments.SingleAsync();
        Assert.Equal(dueAutoRenew.Id, payment.UserId);
        Assert.Equal(PaymentStatus.Succeeded, payment.Status);
        Assert.NotNull(payment.ReceiptNumber);

        notifications.Verify(n => n.CreateNotificationAsync(
            It.Is<CreateNotificationDto>(d => d.UserId == dueAutoRenew.Id),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ProRenewalService_WhenGatewayDeclines_DisablesAutoRenewAndRecordsFailedPayment()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"ProRenewalDecline_{Guid.NewGuid()}").Options);
        var clock = new ManualClock(T0);

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = "decline@pragma.edu.az",
            UserName = "decline@pragma.edu.az",
            FirstName = "Declined",
            LastName = "User",
            IsActive = true,
            AutoRenew = true,
            ProExpiresAtUtc = T0.UtcDateTime.AddMinutes(-2)
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var declinedGateway = new Mock<IPaymentGateway>();
        declinedGateway
            .Setup(g => g.ChargeAsync(It.IsAny<CardDetails>(), It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GatewayChargeResult(GatewayOutcome.Declined, "Visa", "4242", "card_declined", "Declined"));

        var sut = new ProRenewalService(
            db,
            declinedGateway.Object,
            new Mock<IAuditLogService>().Object,
            clock,
            NullLogger<ProRenewalService>.Instance);

        var summary = await sut.ProcessDueRenewalsAsync();

        Assert.Equal(1, summary.ProcessedCount);
        Assert.Equal(0, summary.RenewedCount);
        Assert.Equal(1, summary.FailedCount);
        Assert.False(user.AutoRenew);
        Assert.False(user.IsProActiveAt(clock.GetUtcNow().UtcDateTime));

        var failedPayment = await db.ProPayments.SingleAsync();
        Assert.Equal(PaymentStatus.Failed, failedPayment.Status);
        Assert.Equal("card_declined", failedPayment.FailureCode);
    }
}
