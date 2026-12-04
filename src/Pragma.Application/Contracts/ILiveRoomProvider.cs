using Pragma.Application.Common;

namespace Pragma.Application.Contracts;

public record LiveRoomResult(string RoomName, string Url, DateTime ExpireAtUtc);

public record LiveMeetingParticipant(string UserId, string FullName, string Email);

public record LiveMeetingTokenResult(
    string Token,
    string MeetingUrl,
    string? Provider = null,
    string? Domain = null,
    string? RoomName = null,
    string? AppId = null);

public record LiveRecordingResult(
    string Id,
    string RoomName,
    string Status,
    int DurationSeconds,
    DateTime? CreatedAtUtc);

public record LiveRecordingLinkResult(string DownloadUrl, DateTime ExpireAtUtc);

/// <summary>
/// Canlı video otaq və qeyd provayderi (Daily.co və ya xarici fallback interfeysi).
/// </summary>
public interface ILiveRoomProvider
{
    /// <summary>
    /// API açarı konfiqurasiya edilibsə və provayder aktivdirsə true qaytarır.
    /// Əks halda false (fallback rejimi: müəllim xarici link daxil edir).
    /// </summary>
    bool IsEnabled { get; }

    /// <summary>
    /// Provayderin iframe daxilində prebuilt embed (məs. Daily.co ?t= token) dəstəkləyib-dəstəkləmədiyini göstərir.
    /// </summary>
    bool SupportsPrebuiltEmbed => false;

    /// <summary>
    /// Yeni şəxsi (private) video otaq yaradır.
    /// </summary>
    Task<Result<LiveRoomResult>> CreateRoomAsync(
        string roomName,
        DateTime expireAtUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Otağa qoşulmaq üçün qısaömürlü meeting token generasiya edir.
    /// </summary>
    Task<Result<LiveMeetingTokenResult>> CreateMeetingTokenAsync(
        string roomName,
        bool isOwner,
        DateTime expireAtUtc,
        CancellationToken cancellationToken = default,
        LiveMeetingParticipant? participant = null);

    /// <summary>
    /// Otaq üzrə tamamlanmış video qeydləri gətirir.
    /// </summary>
    Task<Result<IReadOnlyList<LiveRecordingResult>>> GetRecordingsAsync(
        string? roomName = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Video qeydi yükləmək və ya izləmək üçün qısaömürlü link (access-link) qaytarır.
    /// </summary>
    Task<Result<LiveRecordingLinkResult>> GetRecordingAccessLinkAsync(
        string recordingId,
        int validForSecs = 3600,
        CancellationToken cancellationToken = default);
}
