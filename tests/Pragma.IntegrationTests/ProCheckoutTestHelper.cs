using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Pragma.Application.DTOs.Subscription;

namespace Pragma.IntegrationTests;

internal static class ProCheckoutTestHelper
{
    public const string SuccessCard = "4242 4242 4242 4242";
    public const string ThreeDsCard = "4000 0000 0000 3220";
    public const string DeclinedCard = "4000 0000 0000 0002";
    public const string InsufficientFundsCard = "4000 0000 0000 9995";

    public static PayWithCardRequest Card(string number) =>
        new(number, 12, DateTime.UtcNow.Year + 2, "123", "Test Student");

    public static async Task<CheckoutDto> StartCheckoutAsync(HttpClient client, string plan = "monthly")
    {
        var res = await client.PostAsJsonAsync("/api/subscription/checkout", new CreateCheckoutRequest(plan));
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<CheckoutDto>())!;
    }

    public static Task<HttpResponseMessage> PayAsync(HttpClient client, Guid paymentId, string cardNumber) =>
        client.PostAsJsonAsync($"/api/subscription/checkout/{paymentId}/pay", Card(cardNumber));

    public static async Task<CheckoutDto> PurchaseProAsync(HttpClient client, string plan = "monthly")
    {
        var checkout = await StartCheckoutAsync(client, plan);
        var res = await PayAsync(client, checkout.PaymentId, SuccessCard);
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        var paid = (await res.Content.ReadFromJsonAsync<CheckoutDto>())!;
        paid.Status.Should().Be("Succeeded");
        return paid;
    }
}
