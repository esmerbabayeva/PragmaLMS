using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Pragma.Application.Common;
using Pragma.Application.Contracts;

namespace Pragma.Infrastructure.Services;

public class DailyLiveRoomProvider : ILiveRoomProvider
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<DailyLiveRoomProvider> _logger;
    private readonly string? _apiKey;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public DailyLiveRoomProvider(
        HttpClient httpClient,
        IConfiguration configuration,
        ILogger<DailyLiveRoomProvider> logger)
    {
        _httpClient = httpClient;
        _logger = logger;

        _apiKey = configuration["Daily:ApiKey"] ?? Environment.GetEnvironmentVariable("DAILY_API_KEY");
        if (_httpClient.BaseAddress == null)
        {
            _httpClient.BaseAddress = new Uri("https://api.daily.co/v1/");
        }
    }

    public bool IsEnabled => !string.IsNullOrWhiteSpace(_apiKey);
    public bool SupportsPrebuiltEmbed => true;

    public async Task<Result<LiveRoomResult>> CreateRoomAsync(
        string roomName,
        DateTime expireAtUtc,
        CancellationToken cancellationToken = default)
    {
        if (!IsEnabled)
        {
            return Result<LiveRoomResult>.Failure(
                Error.Failure("Daily.Disabled", "Daily.co inteqrasiyası aktiv deyil (API açarı təyin edilməyib)."));
        }

        try
        {
            var expUnix = new DateTimeOffset(expireAtUtc).ToUnixTimeSeconds();
            var payload = new
            {
                name = roomName,
                privacy = "private",
                properties = new
                {
                    exp = expUnix,
                    enable_chat = true,
                    enable_screenshare = true,
                    enable_recording = "cloud"
                }
            };

            using var request = new HttpRequestMessage(HttpMethod.Post, "rooms")
            {
                Content = JsonContent.Create(payload, options: JsonOptions)
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);

            var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
                _logger.LogWarning("Daily.co CreateRoom uğursuz oldu. StatusCode: {StatusCode}, Xəta: {Error}",
                    response.StatusCode, errorBody);
                return Result<LiveRoomResult>.Failure(
                    Error.Failure("Daily.CreateRoomFailed", $"Daily.co otaq yaradıla bilmədi (Status: {(int)response.StatusCode})."));
            }

            var doc = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions, cancellationToken);
            var name = doc.TryGetProperty("name", out var nameProp) ? nameProp.GetString() ?? roomName : roomName;
            var url = doc.TryGetProperty("url", out var urlProp) ? urlProp.GetString() ?? string.Empty : string.Empty;

            return Result<LiveRoomResult>.Success(new LiveRoomResult(name, url, expireAtUtc));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Daily.co CreateRoom zamanı gözlənilməz xəta baş verdi.");
            return Result<LiveRoomResult>.Failure(
                Error.Failure("Daily.Exception", "Daily.co ilə əlaqə zamanı sistem xətası baş verdi."));
        }
    }

    public async Task<Result<LiveMeetingTokenResult>> CreateMeetingTokenAsync(
        string roomName,
        bool isOwner,
        DateTime expireAtUtc,
        CancellationToken cancellationToken = default,
        LiveMeetingParticipant? participant = null)
    {
        if (!IsEnabled)
        {
            return Result<LiveMeetingTokenResult>.Failure(
                Error.Failure("Daily.Disabled", "Daily.co inteqrasiyası aktiv deyil."));
        }

        try
        {
            var expUnix = new DateTimeOffset(expireAtUtc).ToUnixTimeSeconds();
            var payload = new
            {
                properties = new
                {
                    room_name = roomName,
                    is_owner = isOwner,
                    enable_recording = "cloud",
                    exp = expUnix
                }
            };

            using var request = new HttpRequestMessage(HttpMethod.Post, "meeting-tokens")
            {
                Content = JsonContent.Create(payload, options: JsonOptions)
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);

            var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
                _logger.LogWarning("Daily.co CreateMeetingToken uğursuz oldu. StatusCode: {StatusCode}, Xəta: {Error}",
                    response.StatusCode, errorBody);
                return Result<LiveMeetingTokenResult>.Failure(
                    Error.Failure("Daily.TokenCreationFailed", "İclas üçün təhlükəsiz giriş tokeni yaradıla bilmədi."));
            }

            var doc = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions, cancellationToken);
            var token = doc.TryGetProperty("token", out var tokenProp) ? tokenProp.GetString() ?? string.Empty : string.Empty;

            return Result<LiveMeetingTokenResult>.Success(new LiveMeetingTokenResult(token, string.Empty));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Daily.co CreateMeetingToken zamanı xəta baş verdi.");
            return Result<LiveMeetingTokenResult>.Failure(
                Error.Failure("Daily.Exception", "Daily.co token sorğusu zamanı xəta baş verdi."));
        }
    }

    public async Task<Result<IReadOnlyList<LiveRecordingResult>>> GetRecordingsAsync(
        string? roomName = null,
        CancellationToken cancellationToken = default)
    {
        if (!IsEnabled)
        {
            return Result<IReadOnlyList<LiveRecordingResult>>.Failure(
                Error.Failure("Daily.Disabled", "Daily.co inteqrasiyası aktiv deyil."));
        }

        try
        {
            var path = string.IsNullOrWhiteSpace(roomName)
                ? "recordings"
                : $"recordings?room_name={Uri.EscapeDataString(roomName)}";

            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);

            var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
                _logger.LogWarning("Daily.co GetRecordings uğursuz oldu. StatusCode: {StatusCode}, Xəta: {Error}",
                    response.StatusCode, errorBody);
                return Result<IReadOnlyList<LiveRecordingResult>>.Failure(
                    Error.Failure("Daily.RecordingsFailed", "Video qeydlər siyahısı əldə edilə bilmədi."));
            }

            var doc = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions, cancellationToken);
            var list = new List<LiveRecordingResult>();

            if (doc.TryGetProperty("data", out var dataProp) && dataProp.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in dataProp.EnumerateArray())
                {
                    var id = item.TryGetProperty("id", out var idProp) ? idProp.GetString() ?? string.Empty : string.Empty;
                    var room = item.TryGetProperty("room_name", out var rnProp) ? rnProp.GetString() ?? string.Empty : string.Empty;
                    var status = item.TryGetProperty("status", out var stProp) ? stProp.GetString() ?? string.Empty : string.Empty;
                    var duration = item.TryGetProperty("duration", out var durProp) && durProp.TryGetInt32(out var dVal) ? dVal : 0;
                    DateTime? createdAt = null;
                    if (item.TryGetProperty("created_at", out var caProp) && caProp.TryGetInt64(out var caUnix))
                    {
                        createdAt = DateTimeOffset.FromUnixTimeSeconds(caUnix).UtcDateTime;
                    }

                    if (!string.IsNullOrWhiteSpace(id))
                    {
                        list.Add(new LiveRecordingResult(id, room, status, duration, createdAt));
                    }
                }
            }

            return Result<IReadOnlyList<LiveRecordingResult>>.Success(list);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Daily.co GetRecordings sorğusu zamanı xəta baş verdi.");
            return Result<IReadOnlyList<LiveRecordingResult>>.Failure(
                Error.Failure("Daily.Exception", "Video qeydlər sorğulanarkən xəta baş verdi."));
        }
    }

    public async Task<Result<LiveRecordingLinkResult>> GetRecordingAccessLinkAsync(
        string recordingId,
        int validForSecs = 3600,
        CancellationToken cancellationToken = default)
    {
        if (!IsEnabled)
        {
            return Result<LiveRecordingLinkResult>.Failure(
                Error.Failure("Daily.Disabled", "Daily.co inteqrasiyası aktiv deyil."));
        }

        try
        {
            var path = $"recordings/{Uri.EscapeDataString(recordingId)}/access-link?round_to_nearest_day=false";
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);

            var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
                _logger.LogWarning("Daily.co GetRecordingAccessLink uğursuz oldu. StatusCode: {StatusCode}, Xəta: {Error}",
                    response.StatusCode, errorBody);
                return Result<LiveRecordingLinkResult>.Failure(
                    Error.Failure("Daily.AccessLinkFailed", "Video qeyd üçün giriş linki əldə edilə bilmədi."));
            }

            var doc = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions, cancellationToken);
            var link = doc.TryGetProperty("download_link", out var dlProp)
                ? dlProp.GetString() ?? string.Empty
                : (doc.TryGetProperty("url", out var urlProp) ? urlProp.GetString() ?? string.Empty : string.Empty);

            if (string.IsNullOrWhiteSpace(link))
            {
                return Result<LiveRecordingLinkResult>.Failure(
                    Error.Failure("Daily.EmptyLink", "Video linki tapılmadı."));
            }

            return Result<LiveRecordingLinkResult>.Success(
                new LiveRecordingLinkResult(link, DateTime.UtcNow.AddSeconds(validForSecs)));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Daily.co GetRecordingAccessLink zamanı xəta baş verdi.");
            return Result<LiveRecordingLinkResult>.Failure(
                Error.Failure("Daily.Exception", "Video linki generasiya edilərkən xəta baş verdi."));
        }
    }
}
