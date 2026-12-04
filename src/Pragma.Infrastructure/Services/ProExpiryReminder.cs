using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Notifications;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;

namespace Pragma.Infrastructure.Services;

public interface IProExpiryReminder
{
    Task RemindIfDueAsync(Guid userId, DateTime expiresAtUtc, CancellationToken ct = default);
}

/// <summary>
/// Pro bitməsinə 3 gün və ya az qalanda bir dəfə daxili bildiriş yaradır (hər bitmə tarixi üçün bir dəfə).
/// </summary>
public sealed class ProExpiryReminder : IProExpiryReminder
{
    public const int DaysBeforeExpiry = 3;
    public const string Title = "Pro üzvlüyünüz bitmək üzrədir";
    public const string TargetUrl = "/portal/index.html#settings/membership";

    private readonly AppDbContext _db;
    private readonly INotificationService _notifications;
    private readonly TimeProvider _time;

    public ProExpiryReminder(AppDbContext db, INotificationService notifications, TimeProvider time)
    {
        _db = db;
        _notifications = notifications;
        _time = time;
    }

    public async Task RemindIfDueAsync(Guid userId, DateTime expiresAtUtc, CancellationToken ct = default)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var windowStart = expiresAtUtc.AddDays(-DaysBeforeExpiry);
        if (now < windowStart || now >= expiresAtUtc)
            return;

        var alreadySent = await _db.Notifications.AsNoTracking()
            .AnyAsync(n => n.UserId == userId && n.Title == Title && n.CreatedAtUtc >= windowStart, ct);
        if (alreadySent)
            return;

        var localExpiry = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(expiresAtUtc, DateTimeKind.Utc), FinalDeadlineHelper.BakuTimeZone);
        await _notifications.CreateNotificationAsync(new CreateNotificationDto(
            UserId: userId,
            Title: Title,
            Message: $"Pro {localExpiry.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture)} tarixində bitir. Limitsiz AI Mentor və Pro kurslara girişi itirməmək üçün müddəti uzadın.",
            Type: NotificationType.System,
            TargetUrl: TargetUrl), ct);
    }
}
