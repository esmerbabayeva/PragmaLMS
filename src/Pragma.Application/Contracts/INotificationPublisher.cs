using Pragma.Application.DTOs.Notifications;

namespace Pragma.Application.Contracts;

public interface INotificationPublisher
{
    Task PublishAsync(NotificationPushDto notification, CancellationToken ct = default);

    Task PublishManyAsync(IEnumerable<NotificationPushDto> notifications, CancellationToken ct = default);
}
