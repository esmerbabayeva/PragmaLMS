using Pragma.Application.Common;
using Pragma.Application.DTOs.LiveSession;

namespace Pragma.Application.Contracts;

public interface ILiveSessionService
{
    // Köhnə dərs sessiyası metodu (geriyə uyğunluq üçün)
    Task<Result<LiveSessionDto>> GetLessonLiveSessionAsync(Guid lessonId, CancellationToken cancellationToken = default);

    // Kohort canlı dərsləri
    Task<Result<IReadOnlyList<LiveSessionDetailDto>>> GetMyLiveSessionsAsync(
        Guid currentUserId,
        Guid? courseId = null,
        CancellationToken ct = default);

    Task<Result<IReadOnlyList<LiveSessionDetailDto>>> GetCohortLiveSessionsAsync(
        Guid cohortId,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default);

    Task<Result<LiveSessionDetailDto>> GetLiveSessionByIdAsync(
        Guid id,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default);

    Task<Result<Guid>> CreateLiveSessionAsync(
        CreateLiveSessionDto dto,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default);

    Task<Result> UpdateLiveSessionAsync(
        Guid id,
        UpdateLiveSessionDto dto,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default);

    Task<Result> CancelLiveSessionAsync(
        Guid id,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default);

    Task<Result> DeleteLiveSessionAsync(
        Guid id,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default);

    Task<Result<JoinLiveSessionResponseDto>> JoinLiveSessionAsync(
        Guid id,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default);

    Task<Result> SyncRecordingAsync(
        Guid id,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default);

    Task<Result<LiveSessionPlaybackDto>> GetPlaybackUrlAsync(
        Guid id,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default);

    Task<Result<JoinLiveSessionResponseDto>> StartNowAsync(
        Guid cohortId,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default);

    Task<Result> StartLiveSessionAsync(
        Guid id,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default);

    Task<Result> HeartbeatAsync(
        Guid id,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default);

    Task<Result> EndLiveSessionAsync(
        Guid id,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default);

    Task<Result<CohortLiveStatusDto>> GetCohortLiveStatusAsync(
        Guid cohortId,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default);
}
