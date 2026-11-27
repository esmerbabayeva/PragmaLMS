using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Pragma.Application.Common;
using Pragma.Application.Contracts;

namespace Pragma.Infrastructure.Services;

/// <summary>
/// Jitsi Meet əsaslı açıq qaynaqlı və konfiqurasiya edilə bilən canlı video dərslər provayderi.
/// </summary>
public class JitsiLiveRoomProvider : ILiveRoomProvider
{
    private readonly string _domain;
    private readonly ILogger<JitsiLiveRoomProvider> _logger;

    public JitsiLiveRoomProvider(
        IConfiguration configuration,
        ILogger<JitsiLiveRoomProvider> logger)
    {
        _logger = logger;
        _domain = configuration["Jitsi:Domain"] ?? "meet.jit.si";
    }

    public bool IsEnabled => true;
    public bool SupportsPrebuiltEmbed => false;

    public Task<Result<LiveRoomResult>> CreateRoomAsync(
        string roomName,
        DateTime expireAtUtc,
        CancellationToken cancellationToken = default)
    {
        var sanitized = Regex.Replace(roomName, @"[^a-zA-Z0-9\-_]", "-").ToLowerInvariant().Trim('-');
        var randomSuffix = $"{Guid.NewGuid():N}";
        var baseName = sanitized.StartsWith("pragma-", StringComparison.OrdinalIgnoreCase)
            ? sanitized
            : $"pragma-{sanitized}";
        var finalRoomName = string.IsNullOrWhiteSpace(sanitized)
            ? $"pragma-{randomSuffix}"
            : $"{baseName}-{randomSuffix}";

        var url = $"https://{_domain}/{finalRoomName}";
        _logger.LogInformation("Jitsi otağı generasiya edildi: {RoomName}", finalRoomName);

        return Task.FromResult(Result<LiveRoomResult>.Success(new LiveRoomResult(
            RoomName: finalRoomName,
            Url: url,
            ExpireAtUtc: expireAtUtc
        )));
    }

    public Task<Result<LiveMeetingTokenResult>> CreateMeetingTokenAsync(
        string roomName,
        bool isOwner,
        DateTime expireAtUtc,
        CancellationToken cancellationToken = default)
    {
        var meetingUrl = $"https://{_domain}/{roomName}";
        return Task.FromResult(Result<LiveMeetingTokenResult>.Success(new LiveMeetingTokenResult(
            Token: string.Empty,
            MeetingUrl: meetingUrl
        )));
    }

    public Task<Result<IReadOnlyList<LiveRecordingResult>>> GetRecordingsAsync(
        string? roomName = null,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Result<IReadOnlyList<LiveRecordingResult>>.Success(
            Array.Empty<LiveRecordingResult>()
        ));
    }

    public Task<Result<LiveRecordingLinkResult>> GetRecordingAccessLinkAsync(
        string recordingId,
        int validForSecs = 3600,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Result<LiveRecordingLinkResult>.Failure(
            Error.NotFound("LiveRecording.NotFound", "Jitsi Meet yerli qeydləri istifadəçinin şəxsi buludunda saxlanılır.")));
    }
}
