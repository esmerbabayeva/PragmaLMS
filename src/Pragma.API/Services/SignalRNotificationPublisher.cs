using Microsoft.AspNetCore.SignalR;
using Pragma.API.Hubs;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Notifications;

namespace Pragma.API.Services;

public sealed class SignalRNotificationPublisher : INotificationPublisher
{
    public const string ClientMethodName = "notificationReceived";

    private readonly IHubContext<NotificationHub> _hubContext;
    private readonly ILogger<SignalRNotificationPublisher> _logger;

    public SignalRNotificationPublisher(
        IHubContext<NotificationHub> hubContext,
        ILogger<SignalRNotificationPublisher> logger)
    {
        _hubContext = hubContext;
        _logger = logger;
    }

    public async Task PublishAsync(NotificationPushDto notification, CancellationToken ct = default)
    {
        if (notification.UserId == Guid.Empty)
            return;

        try
        {
            var payload = ToRealtimePayload(notification);
            await _hubContext.Clients
                .User(notification.UserId.ToString("D"))
                .SendAsync(ClientMethodName, payload, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "SignalR real-time notification push failed. NotificationId: {NotificationId}, UserId: {UserId}",
                notification.Id,
                notification.UserId);
        }
    }

    public async Task PublishManyAsync(IEnumerable<NotificationPushDto> notifications, CancellationToken ct = default)
    {
        foreach (var notification in notifications)
        {
            if (ct.IsCancellationRequested)
                break;

            await PublishAsync(notification, ct);
        }
    }

    private static NotificationRealtimePayload ToRealtimePayload(NotificationPushDto notification) =>
        new(
            Id: notification.Id,
            Type: notification.Type.ToString(),
            Title: notification.Title,
            Message: notification.Message,
            CreatedAtUtc: notification.CreatedAtUtc,
            Link: notification.Link);

    private sealed record NotificationRealtimePayload(
        Guid Id,
        string Type,
        string Title,
        string Message,
        DateTime CreatedAtUtc,
        string? Link);
}
