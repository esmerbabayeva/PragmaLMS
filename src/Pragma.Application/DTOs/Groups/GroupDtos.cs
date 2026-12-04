using Pragma.Application.DTOs.LiveSession;
using Pragma.Domain.Enums;

namespace Pragma.Application.DTOs.Groups;

public record NextLiveSessionSummaryDto(
    Guid SessionId,
    string Title,
    DateTime ScheduledStartUtc
);

public record GroupCardDto(
    Guid CohortId,
    string Name,
    string CourseName,
    string TeacherName,
    string? TeacherAvatarUrl,
    int StudentCount,
    bool IsLive,
    Guid? LiveSessionId,
    NextLiveSessionSummaryDto? NextSession,
    int ColorSeed
);

public record GroupParticipantDto(
    Guid UserId,
    string FullName,
    string? AvatarUrl,
    string Role
);

public record GroupDetailDto(
    Guid CohortId,
    string Name,
    string CourseName,
    string TeacherName,
    string? TeacherAvatarUrl,
    int StudentCount,
    int ColorSeed,
    CohortStatus Status,
    DateTime StartDate,
    DateTime? EndDate,
    CohortLiveStatusDto LiveStatus,
    IReadOnlyList<GroupParticipantDto> Participants,
    IReadOnlyList<LiveSessionDetailDto> UpcomingSessions,
    IReadOnlyList<LiveSessionDetailDto> PastSessions,
    bool CanHost = false
);
