using Microsoft.Extensions.Caching.Memory;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.AiMentor;
using Pragma.Domain.Enums;

namespace Pragma.Infrastructure.Services;

/// <summary>
/// Gündəlik AI Mentor kvotası. Sayğac proses yaddaşında saxlanır (UTC gecəyarısı sıfırlanır); artırma kilid altında atomikdir.
/// </summary>
public class AiQuotaService : IAiQuotaService
{
    private static readonly object CounterLock = new();

    private readonly IMemoryCache _cache;
    private readonly ICurrentUserService _currentUser;
    private readonly IUserLookupService? _userLookup;
    private readonly AiSettings _settings;

    public AiQuotaService(IMemoryCache cache, ICurrentUserService currentUser, AiSettings settings, IUserLookupService? userLookup = null)
    {
        _cache = cache;
        _currentUser = currentUser;
        _settings = settings;
        _userLookup = userLookup;
    }

    public int DailyLimit => _settings.FreeDailyLimit;

    public async Task<AiQuotaDto> GetQuotaAsync(CancellationToken ct = default)
    {
        if (await IsUnlimitedAsync(ct))
            return new AiQuotaDto(IsUnlimited: true, DailyLimit: null, UsedToday: 0, RemainingToday: null);

        var used = ReadCount(_currentUser.UserId!.Value);
        return new AiQuotaDto(IsUnlimited: false, DailyLimit: DailyLimit, UsedToday: used, RemainingToday: Math.Max(0, DailyLimit - used));
    }

    public async Task<bool> TryConsumeAsync(CancellationToken ct = default)
    {
        if (await IsUnlimitedAsync(ct))
            return true;

        var key = KeyFor(_currentUser.UserId!.Value);
        lock (CounterLock)
        {
            var used = _cache.TryGetValue(key, out int count) ? count : 0;
            if (used >= DailyLimit)
                return false;
            _cache.Set(key, used + 1, NextUtcMidnight());
            return true;
        }
    }

    public void Refund()
    {
        if (!_currentUser.UserId.HasValue || DailyLimit <= 0)
            return;

        var key = KeyFor(_currentUser.UserId.Value);
        lock (CounterLock)
        {
            if (_cache.TryGetValue(key, out int count) && count > 0)
                _cache.Set(key, count - 1, NextUtcMidnight());
        }
    }

    private async Task<bool> IsUnlimitedAsync(CancellationToken ct)
    {
        if (DailyLimit <= 0 || !_currentUser.UserId.HasValue)
            return true;

        if (_currentUser.IsInRole(UserRoles.Admin) || _currentUser.IsInRole(UserRoles.Teacher) || _currentUser.IsInRole(UserRoles.Instructor))
            return true;

        if (_userLookup == null)
            return false;

        var user = await _userLookup.GetUserByIdAsync(_currentUser.UserId.Value, ct);
        return user?.IsPro ?? false;
    }

    private int ReadCount(Guid userId) => _cache.TryGetValue(KeyFor(userId), out int count) ? count : 0;

    private static string KeyFor(Guid userId) => $"ai_daily_{userId}_{DateTime.UtcNow:yyyyMMdd}";

    private static DateTimeOffset NextUtcMidnight() => new(DateTime.UtcNow.Date.AddDays(1), TimeSpan.Zero);
}
