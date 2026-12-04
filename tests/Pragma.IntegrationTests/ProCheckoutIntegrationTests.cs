using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Subscription;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Identity;
using Xunit;

namespace Pragma.IntegrationTests;

public class ProCheckoutIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public ProCheckoutIntegrationTests(CustomWebApplicationFactory factory) => _factory = factory;

    private async Task<HttpClient> LoginNewStudentAsync() => (await LoginNewStudentWithEmailAsync()).Client;

    private async Task<(HttpClient Client, string Email)> LoginNewStudentWithEmailAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var email = $"checkout_{Guid.NewGuid():N}@pragma.edu.az";
        var user = new ApplicationUser { Email = email, UserName = email, FirstName = "Pay", LastName = "Student", IsActive = true };
        (await userManager.CreateAsync(user, CustomWebApplicationFactory.TestDefaultPassword)).Succeeded.Should().BeTrue();
        await userManager.AddToRoleAsync(user, UserRoles.Student);

        var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(email, CustomWebApplicationFactory.TestDefaultPassword));
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        var token = (await login.Content.ReadFromJsonAsync<AuthResponseDto>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        return (client, email);
    }

    private static async Task<SubscriptionStatusDto> StatusAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<SubscriptionStatusDto>("/api/subscription/status"))!;

    [Fact]
    public async Task Plans_AreAnonymous_AndPriced()
    {
        var plans = await _factory.CreateClient().GetFromJsonAsync<List<ProPlanDto>>("/api/subscription/plans");

        plans.Should().HaveCount(2);
        plans!.Single(p => p.Code == "monthly").Price.Should().Be(19.90m);
        plans.Single(p => p.Code == "yearly").SavingsPercent.Should().Be(25);
    }

    [Fact]
    public async Task FreeUpgradeEndpoint_NoLongerExists()
    {
        var client = await LoginNewStudentAsync();

        (await client.PostAsync("/api/subscription/upgrade", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await StatusAsync(client)).IsPro.Should().BeFalse();
    }

    [Fact]
    public async Task Checkout_DeclineThenSuccess_GrantsProOnlyAfterPayment()
    {
        var client = await LoginNewStudentAsync();

        var checkout = await ProCheckoutTestHelper.StartCheckoutAsync(client);
        checkout.Status.Should().Be("Pending");
        (await StatusAsync(client)).IsPro.Should().BeFalse();

        var declined = await ProCheckoutTestHelper.PayAsync(client, checkout.PaymentId, ProCheckoutTestHelper.InsufficientFundsCard);
        declined.StatusCode.Should().Be(HttpStatusCode.PaymentRequired);
        using (var problem = JsonDocument.Parse(await declined.Content.ReadAsStringAsync()))
        {
            problem.RootElement.GetProperty("title").GetString().Should().Be("Payment.Declined");
            problem.RootElement.GetProperty("declineCode").GetString().Should().Be("insufficient_funds");
            problem.RootElement.TryGetProperty("traceId", out _).Should().BeTrue();
        }
        (await StatusAsync(client)).IsPro.Should().BeFalse();

        var paid = await ProCheckoutTestHelper.PayAsync(client, checkout.PaymentId, ProCheckoutTestHelper.SuccessCard);
        paid.StatusCode.Should().Be(HttpStatusCode.OK);
        var receipt = (await paid.Content.ReadFromJsonAsync<CheckoutDto>())!;
        receipt.ReceiptNumber.Should().StartWith("PRG-");
        receipt.CardLast4.Should().Be("4242");

        var status = await StatusAsync(client);
        status.IsPro.Should().BeTrue();
        status.DaysRemaining.Should().BeInRange(29, 31);

        var history = await client.GetFromJsonAsync<JsonElement>("/api/subscription/payments");
        history.GetProperty("totalCount").GetInt32().Should().Be(1);
        history.GetProperty("items")[0].GetProperty("status").GetString().Should().Be("Succeeded");
        history.GetRawText().Should().NotContain("4242424242424242");
    }

    [Fact]
    public async Task Receipt_DownloadsPdfForOwnerOnly()
    {
        var owner = await LoginNewStudentAsync();
        var stranger = await LoginNewStudentAsync();
        var paid = await ProCheckoutTestHelper.PurchaseProAsync(owner);

        var res = await owner.GetAsync($"/api/subscription/payments/{paid.PaymentId}/receipt");
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        res.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        var bytes = await res.Content.ReadAsByteArrayAsync();
        System.Text.Encoding.ASCII.GetString(bytes, 0, 4).Should().Be("%PDF");

        (await stranger.GetAsync($"/api/subscription/payments/{paid.PaymentId}/receipt")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Status_ProEndingSoon_CreatesSingleReminderNotification()
    {
        var (client, email) = await LoginNewStudentWithEmailAsync();
        (await StatusAsync(client)).IsPro.Should().BeFalse();
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByEmailAsync(email);
            user!.IsPro = true;
            user.ProExpiresAtUtc = DateTime.UtcNow.AddDays(2);
            (await userManager.UpdateAsync(user)).Succeeded.Should().BeTrue();
        }

        await StatusAsync(client);
        await StatusAsync(client);

        var notifications = await client.GetFromJsonAsync<JsonElement>("/api/v1/notifications?pageSize=50");
        var reminders = notifications.GetProperty("items").EnumerateArray()
            .Count(n => n.GetProperty("title").GetString() == "Pro üzvlüyünüz bitmək üzrədir");
        reminders.Should().Be(1);
    }

    [Fact]
    public async Task Checkout_ThreeDsCard_RequiresBankCode()
    {
        var client = await LoginNewStudentAsync();
        var checkout = await ProCheckoutTestHelper.StartCheckoutAsync(client, "yearly");

        var pay = await ProCheckoutTestHelper.PayAsync(client, checkout.PaymentId, ProCheckoutTestHelper.ThreeDsCard);
        pay.StatusCode.Should().Be(HttpStatusCode.OK);
        (await pay.Content.ReadFromJsonAsync<CheckoutDto>())!.Status.Should().Be("RequiresAction");
        (await StatusAsync(client)).IsPro.Should().BeFalse();

        var wrong = await client.PostAsJsonAsync($"/api/subscription/checkout/{checkout.PaymentId}/confirm-3ds", new ConfirmThreeDsRequest("000000"));
        wrong.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var ok = await client.PostAsJsonAsync($"/api/subscription/checkout/{checkout.PaymentId}/confirm-3ds", new ConfirmThreeDsRequest("123456"));
        ok.StatusCode.Should().Be(HttpStatusCode.OK);
        (await StatusAsync(client)).DaysRemaining.Should().BeInRange(364, 366);
    }

    [Fact]
    public async Task Checkout_BelongsToOwnerOnly()
    {
        var owner = await LoginNewStudentAsync();
        var stranger = await LoginNewStudentAsync();
        var checkout = await ProCheckoutTestHelper.StartCheckoutAsync(owner);

        (await stranger.GetAsync($"/api/subscription/checkout/{checkout.PaymentId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ProCheckoutTestHelper.PayAsync(stranger, checkout.PaymentId, ProCheckoutTestHelper.SuccessCard))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await StatusAsync(stranger)).IsPro.Should().BeFalse();
    }

    [Fact]
    public async Task Checkout_InvalidCardAndPlan_Return400()
    {
        var client = await LoginNewStudentAsync();

        (await client.PostAsJsonAsync("/api/subscription/checkout", new CreateCheckoutRequest("lifetime")))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var checkout = await ProCheckoutTestHelper.StartCheckoutAsync(client);
        (await ProCheckoutTestHelper.PayAsync(client, checkout.PaymentId, "4242 4242 4242 4241"))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Checkout_RequiresAuthentication()
    {
        var anonymous = _factory.CreateClient();
        (await anonymous.PostAsJsonAsync("/api/subscription/checkout", new CreateCheckoutRequest("monthly")))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Cancel_KeepsProActiveUntilExpiry_AllowsReactivate_AndDevRenewalExtendsOneMonth()
    {
        var (client, email) = await LoginNewStudentWithEmailAsync();

        // 1. Purchase Pro -> AutoRenew = true
        await ProCheckoutTestHelper.PurchaseProAsync(client);
        var active = await StatusAsync(client);
        active.IsPro.Should().BeTrue();
        active.AutoRenew.Should().BeTrue();
        var originalExpiry = active.ExpiresAtUtc!.Value;

        // 2. Cancel -> remains Pro until paid period ends, AutoRenew = false
        var cancelRes = await client.PostAsync("/api/subscription/cancel", null);
        cancelRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var cancelled = await cancelRes.Content.ReadFromJsonAsync<SubscriptionStatusDto>();
        cancelled!.IsPro.Should().BeTrue();
        cancelled.AutoRenew.Should().BeFalse();
        cancelled.ExpiresAtUtc.Should().Be(originalExpiry);
        cancelled.Message.Should().Contain("avtomatik yenilənmə söndürülüb");

        // 3. Second cancel returns 409 Conflict
        (await client.PostAsync("/api/subscription/cancel", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        // 4. Reactivate restores AutoRenew = true without payment
        var reactivateRes = await client.PostAsync("/api/subscription/reactivate", null);
        reactivateRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var reactivated = await reactivateRes.Content.ReadFromJsonAsync<SubscriptionStatusDto>();
        reactivated!.IsPro.Should().BeTrue();
        reactivated.AutoRenew.Should().BeTrue();

        // 5. Dev simulation: expire now -> trigger renewal -> extends by 1 month
        var simRes = await client.PostAsync("/api/subscription/dev/simulate-expiry", null);
        simRes.StatusCode.Should().Be(HttpStatusCode.OK);
        (await StatusAsync(client)).IsPro.Should().BeFalse();

        var renewRes = await client.PostAsync("/api/subscription/dev/run-renewal", null);
        renewRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var summary = await renewRes.Content.ReadFromJsonAsync<ProRenewalSummaryDto>();
        summary!.RenewedCount.Should().BeGreaterThanOrEqualTo(1);

        var renewed = await StatusAsync(client);
        renewed.IsPro.Should().BeTrue();
        renewed.AutoRenew.Should().BeTrue();
        renewed.ExpiresAtUtc.Should().BeAfter(DateTime.UtcNow.AddDays(25));

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByEmailAsync(email);
        user!.IsProActive.Should().BeTrue();
    }

    [Fact]
    public async Task CancelledPro_WhenExpired_SwitchesToFreeAndBlocksProContent()
    {
        Guid proCourseId;
        Guid regularLessonId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Pragma.Infrastructure.Persistence.AppDbContext>();
            var category = new Pragma.Domain.Entities.Category { Name = "ProLifecycleCat", Slug = $"pro-life-{Guid.NewGuid():N}" };
            var course = new Pragma.Domain.Entities.Course
            {
                Title = "Pro Lifecycle Course",
                Slug = $"pro-life-course-{Guid.NewGuid():N}",
                Status = CourseStatus.Published,
                IsPro = true,
                IsFree = false,
                Price = 99m,
                DeliveryMode = DeliveryMode.SelfPaced,
                Category = category,
                InstructorId = Guid.NewGuid()
            };
            var module = new Pragma.Domain.Entities.Module { Course = course, Title = "M1", OrderIndex = 1 };
            var lesson = new Pragma.Domain.Entities.Lesson { Module = module, Title = "Pro Lesson", IsPreview = false, OrderIndex = 1 };
            db.AddRange(category, course, module, lesson);
            await db.SaveChangesAsync();
            proCourseId = course.Id;
            regularLessonId = lesson.Id;
        }

        var client = await LoginNewStudentAsync();
        await ProCheckoutTestHelper.PurchaseProAsync(client);

        // Cancel Pro -> still active -> can enroll and read Pro lesson
        (await client.PostAsync("/api/subscription/cancel", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.PostAsync($"/api/courses/{proCourseId}/enroll", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync($"/api/lessons/{regularLessonId}")).StatusCode.Should().Be(HttpStatusCode.OK);

        // Simulate expiry & run renewal -> AutoRenew is false, so user becomes Free and Pro access is revoked
        (await client.PostAsync("/api/subscription/dev/simulate-expiry", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.PostAsync("/api/subscription/dev/run-renewal", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        var status = await StatusAsync(client);
        status.IsPro.Should().BeFalse();
        status.AutoRenew.Should().BeFalse();
        status.PlanName.Should().Be("Free");

        (await client.GetAsync($"/api/lessons/{regularLessonId}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await client.PostAsync("/api/subscription/reactivate", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }
}
