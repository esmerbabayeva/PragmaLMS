using Pragma.Domain.Enums;

namespace Pragma.Application.DTOs.LiveSession;

public record LiveSessionDto(
    Guid LessonId,
    string LessonTitle,
    string RoomName,
    string MeetingUrl,
    bool IsInstructor,
    string? Token = null,
    string? Provider = null,
    string? Domain = null,
    string? AppId = null,
    DateTime? ValidUntilUtc = null
);

public record CreateLiveSessionDto(
    Guid CohortId,
    string Title,
    DateTime ScheduledStartUtc,
    int DurationMinutes = 90,
    string? MeetingUrl = null,
    string? RecordingUrl = null
);

public record UpdateLiveSessionDto(
    string Title,
    DateTime ScheduledStartUtc,
    int DurationMinutes = 90,
    string? MeetingUrl = null,
    string? RecordingUrl = null
);

public record LiveSessionDetailDto(
    Guid Id,
    Guid CohortId,
    string CohortName,
    string Title,
    DateTime ScheduledStartUtc,
    int DurationMinutes,
    LiveSessionStatus Status,
    string? RoomName,
    string? MeetingUrl,
    string? RecordingId,
    string? RecordingUrl,
    bool IsJoinable,
    bool HasRecording,
    DateTime CreatedAtUtc
);

public record JoinLiveSessionResponseDto(
    string? Token,
    string MeetingUrl,
    bool IsDailyPrebuilt,
    bool IsOwner,
    DateTime? ValidUntilUtc,
    string? Provider = null,
    string? Domain = null,
    string? RoomName = null,
    string? AppId = null,
    Guid? SessionId = null
);

public record CohortLiveStatusDto(
    bool IsLive,
    Guid? SessionId,
    DateTime? StartedAtUtc,
    string? TeacherName
);

public record LiveSessionPlaybackDto(
    string PlaybackUrl,
    bool IsTemporary,
    DateTime? ExpiresAtUtc
);
