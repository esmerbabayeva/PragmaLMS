using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.LiveSession;
using Pragma.Application.DTOs.Notifications;
using Pragma.Application.Validators.LiveSessions;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;

namespace Pragma.Application.Services;

public class LiveSessionService : ILiveSessionService
{
    private readonly IAppDbContext _context;
    private readonly ICurrentUserService _currentUserService;
    private readonly ICourseAccessService _accessService;
    private readonly ILiveRoomProvider _liveRoomProvider;
    private readonly ILogger<LiveSessionService> _logger;
    private readonly IUserLookupService? _userLookupService;
    private readonly IValidator<CreateLiveSessionDto> _createValidator;
    private readonly IValidator<UpdateLiveSessionDto> _updateValidator;
    private readonly INotificationService? _notificationService;

    public LiveSessionService(
        IAppDbContext context,
        ICurrentUserService currentUserService,
        ICourseAccessService accessService,
        ILiveRoomProvider liveRoomProvider,
        ILogger<LiveSessionService> logger,
        IUserLookupService? userLookupService = null,
        IValidator<CreateLiveSessionDto>? createValidator = null,
        IValidator<UpdateLiveSessionDto>? updateValidator = null,
        INotificationService? notificationService = null)
    {
        _context = context;
        _currentUserService = currentUserService;
        _accessService = accessService;
        _liveRoomProvider = liveRoomProvider;
        _logger = logger;
        _userLookupService = userLookupService;
        _createValidator = createValidator ?? new CreateLiveSessionValidator();
        _updateValidator = updateValidator ?? new UpdateLiveSessionValidator();
        _notificationService = notificationService;
    }

    public async Task<Result<LiveSessionDto>> GetLessonLiveSessionAsync(Guid lessonId, CancellationToken cancellationToken = default)
    {
        var currentUserId = _currentUserService.UserId;
        if (!currentUserId.HasValue)
            return Result<LiveSessionDto>.Failure(Error.Unauthorized("İstifadəçi autentifikasiyadan keçməyib."));

        var canAccess = await _accessService.CanAccessLessonAsync(lessonId, currentUserId, cancellationToken);
        if (!canAccess)
            return Result<LiveSessionDto>.Failure(Error.Forbidden("Bu dərsin canlı yayımına qatılmaq icazəniz yoxdur."));

        var lesson = await _context.Lessons
            .AsNoTracking()
            .Include(l => l.Module)
                .ThenInclude(m => m!.Course)
            .FirstOrDefaultAsync(l => l.Id == lessonId && !l.IsDeleted, cancellationToken);

        if (lesson == null)
            return Result<LiveSessionDto>.Failure(Error.NotFound("Dərs tapılmadı."));

        var course = lesson.Module!.Course!;
        var isInstructor = course.InstructorId == currentUserId.Value || _currentUserService.IsInRole(UserRoles.Admin);

        var roomName = $"pragma-live-{course.Slug}-{lesson.Id.ToString()[..8]}";
        var validUntilUtc = DateTime.UtcNow.AddHours(LessonLiveTokenHours);
        var participant = await BuildParticipantAsync(currentUserId.Value, cancellationToken);
        var canModerate = await CanModerateAsync(currentUserId.Value, isInstructor, cancellationToken);

        var tokenResult = await _liveRoomProvider.CreateMeetingTokenAsync(
            roomName, canModerate, validUntilUtc, cancellationToken, participant);
        if (tokenResult.IsFailure)
            return Result<LiveSessionDto>.Failure(tokenResult.Error);

        var meeting = tokenResult.Value;
        var hasToken = !string.IsNullOrEmpty(meeting.Token);

        return Result<LiveSessionDto>.Success(new LiveSessionDto(
            lesson.Id,
            lesson.Title,
            meeting.RoomName ?? roomName,
            meeting.MeetingUrl,
            isInstructor,
            hasToken ? meeting.Token : null,
            meeting.Provider,
            meeting.Domain,
            meeting.AppId,
            hasToken ? validUntilUtc : null
        ));
    }

    private const int LessonLiveTokenHours = 4;

    private Task<bool> IsCohortHostAsync(Cohort cohort, Guid userId, CancellationToken ct) =>
        CohortHostAccess.CanHostAsync(_context, _userLookupService, cohort, userId, _currentUserService.IsInRole(UserRoles.Instructor), ct);

    private async Task<Error?> GetScheduleAccessErrorAsync(Cohort cohort, Guid userId, bool isAdmin, CancellationToken ct)
    {
        if (await IsCohortHostAsync(cohort, userId, ct)) return null;

        if (isAdmin)
            return Error.Forbidden("LiveSession.AdminCannotManage",
                "Admin qrupun dərs cədvəlini idarə etmir. Dərsləri qrupun müəllimi və ya kursun təsdiqlənmiş instruktoru planlaşdırır.");

        if (_currentUserService.IsInRole(UserRoles.Instructor) && await CohortHostAccess.IsPendingAsync(_userLookupService, userId, ct))
            return CohortHostAccess.PendingInstructorError();

        return Error.Forbidden("LiveSession.NotCohortHost",
            "Dərsləri yalnız qrupun müəllimi və ya kursun təsdiqlənmiş instruktoru idarə edə bilər.");
    }

    private async Task<bool> CanModerateAsync(Guid userId, bool isOwner, CancellationToken ct)
    {
        if (!isOwner) return false;
        return _userLookupService == null || !await _userLookupService.IsPendingInstructorAsync(userId, ct);
    }

    private async Task<LiveMeetingParticipant?> BuildParticipantAsync(Guid userId, CancellationToken ct)
    {
        if (_userLookupService == null)
            return null;

        var userInfo = await _userLookupService.GetUserByIdAsync(userId, ct);
        return userInfo == null
            ? null
            : new LiveMeetingParticipant(userInfo.Id.ToString(), userInfo.FullName, userInfo.Email);
    }

    public async Task<Result<IReadOnlyList<LiveSessionDetailDto>>> GetMyLiveSessionsAsync(
        Guid currentUserId,
        Guid? courseId = null,
        CancellationToken ct = default)
    {
        var enrollmentQuery = _context.CohortEnrollments
            .AsNoTracking()
            .Where(ce => ce.StudentId == currentUserId
                && ce.Status != CohortEnrollmentStatus.Dropped
                && !ce.IsDeleted
                && ce.Cohort != null
                && !ce.Cohort.IsDeleted);

        if (courseId.HasValue)
        {
            enrollmentQuery = enrollmentQuery.Where(ce => ce.Cohort!.CourseId == courseId.Value);
        }

        var activeCohortIds = await enrollmentQuery
            .Select(ce => ce.CohortId)
            .Distinct()
            .ToListAsync(ct);

        if (activeCohortIds.Count == 0)
        {
            return Result<IReadOnlyList<LiveSessionDetailDto>>.Success(Array.Empty<LiveSessionDetailDto>());
        }

        var now = DateTime.UtcNow;
        await MarkStaleLiveSessionsAsEndedAsync(null, now, ct);

        var sessions = await _context.LiveSessions
            .AsNoTracking()
            .Include(s => s.Cohort)
            .Where(s => activeCohortIds.Contains(s.CohortId) && !s.IsDeleted)
            .OrderBy(s => s.ScheduledStartUtc)
            .ToListAsync(ct);

        var resultList = sessions
            .Select(s => MapToDetailDto(s, s.Cohort?.Name ?? string.Empty, isOwner: false, now))
            .Where(d => d.Status == LiveSessionStatus.Scheduled || d.Status == LiveSessionStatus.Live)
            .ToList();

        return Result<IReadOnlyList<LiveSessionDetailDto>>.Success(resultList);
    }

    public async Task<Result<IReadOnlyList<LiveSessionDetailDto>>> GetCohortLiveSessionsAsync(
        Guid cohortId,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default)
    {
        var cohort = await _context.Cohorts
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == cohortId && !c.IsDeleted, ct);

        if (cohort == null)
            return Result<IReadOnlyList<LiveSessionDetailDto>>.Failure(Error.NotFound("Kohort tapılmadı."));

        var isTeacher = cohort.TeacherId == currentUserId;
        var isEnrolled = !isAdmin && !isTeacher && await _context.CohortEnrollments
            .AsNoTracking()
            .AnyAsync(ce => ce.CohortId == cohortId && ce.StudentId == currentUserId && ce.Status != CohortEnrollmentStatus.Dropped && !ce.IsDeleted, ct);

        if (!isAdmin && !isTeacher && !isEnrolled)
            return Result<IReadOnlyList<LiveSessionDetailDto>>.Failure(Error.Forbidden("Bu qrupun dərslərini görmək icazəniz yoxdur."));

        var now = DateTime.UtcNow;
        await MarkStaleLiveSessionsAsEndedAsync(cohortId, now, ct);

        var sessions = await _context.LiveSessions
            .AsNoTracking()
            .Where(s => s.CohortId == cohortId && !s.IsDeleted)
            .OrderBy(s => s.ScheduledStartUtc)
            .ToListAsync(ct);

        var isOwner = isAdmin || isTeacher;
        var resultList = sessions.Select(s => MapToDetailDto(s, cohort.Name, isOwner, now)).ToList();

        return Result<IReadOnlyList<LiveSessionDetailDto>>.Success(resultList);
    }

    private static LiveSessionDetailDto MapToDetailDto(LiveSession s, string cohortName, bool isOwner, DateTime now)
    {
        var effectiveStatus = ResolveEffectiveStatus(s, now);
        var isJoinable = effectiveStatus != LiveSessionStatus.Cancelled
            && effectiveStatus != LiveSessionStatus.Ended
            && (isOwner || effectiveStatus == LiveSessionStatus.Live);

        var hasRecording = !string.IsNullOrWhiteSpace(s.RecordingId) || !string.IsNullOrWhiteSpace(s.RecordingUrl);

        return new LiveSessionDetailDto(
            s.Id,
            s.CohortId,
            cohortName,
            s.Title,
            s.ScheduledStartUtc,
            s.DurationMinutes,
            effectiveStatus,
            s.RoomName,
            (isOwner || isJoinable) ? s.MeetingUrl : null,
            s.RecordingId,
            s.RecordingUrl,
            isJoinable,
            hasRecording,
            s.CreatedAtUtc
        );
    }

    public async Task<Result<LiveSessionDetailDto>> GetLiveSessionByIdAsync(
        Guid id,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default)
    {
        var session = await _context.LiveSessions
            .AsNoTracking()
            .Include(s => s.Cohort)
            .FirstOrDefaultAsync(s => s.Id == id && !s.IsDeleted, ct);

        if (session == null || session.Cohort == null)
            return Result<LiveSessionDetailDto>.Failure(Error.NotFound("Canlı dərs tapılmadı."));

        var isTeacher = session.Cohort.TeacherId == currentUserId;
        var isEnrolled = !isAdmin && !isTeacher && await _context.CohortEnrollments
            .AsNoTracking()
            .AnyAsync(ce => ce.CohortId == session.CohortId && ce.StudentId == currentUserId && ce.Status != CohortEnrollmentStatus.Dropped && !ce.IsDeleted, ct);

        if (!isAdmin && !isTeacher && !isEnrolled)
            return Result<LiveSessionDetailDto>.Failure(Error.Forbidden("Bu dərsi görmək icazəniz yoxdur."));

        var now = DateTime.UtcNow;
        await MarkStaleLiveSessionsAsEndedAsync(session.CohortId, now, ct);
        var effectiveStatus = ResolveEffectiveStatus(session, now);
        bool isJoinable = (effectiveStatus != LiveSessionStatus.Cancelled && effectiveStatus != LiveSessionStatus.Ended) &&
            (isAdmin || isTeacher || effectiveStatus == LiveSessionStatus.Live);

        var hasRecording = !string.IsNullOrWhiteSpace(session.RecordingId) || !string.IsNullOrWhiteSpace(session.RecordingUrl);

        return Result<LiveSessionDetailDto>.Success(new LiveSessionDetailDto(
            session.Id,
            session.CohortId,
            session.Cohort.Name,
            session.Title,
            session.ScheduledStartUtc,
            session.DurationMinutes,
            effectiveStatus,
            session.RoomName,
            (isAdmin || isTeacher || isJoinable) ? session.MeetingUrl : null,
            session.RecordingId,
            session.RecordingUrl,
            isJoinable,
            hasRecording,
            session.CreatedAtUtc
        ));
    }

    public static LiveSessionStatus ResolveEffectiveStatus(LiveSession session, DateTime nowUtc)
    {
        if (session.Status == LiveSessionStatus.Cancelled)
        {
            return LiveSessionStatus.Cancelled;
        }

        if (session.Status == LiveSessionStatus.Ended)
        {
            return LiveSessionStatus.Ended;
        }

        if (session.Status == LiveSessionStatus.Live)
        {
            return LiveSessionStaleness.IsStale(session, nowUtc) ? LiveSessionStatus.Ended : LiveSessionStatus.Live;
        }

        if (!session.IsInstant && nowUtc > session.ScheduledStartUtc.AddMinutes(session.DurationMinutes))
        {
            return LiveSessionStatus.Ended;
        }

        return LiveSessionStatus.Scheduled;
    }

    private Task MarkStaleLiveSessionsAsEndedAsync(Guid? cohortId, DateTime nowUtc, CancellationToken ct) =>
        LiveSessionStaleness.MarkStaleAsEndedAsync(_context, cohortId, nowUtc, ct);

    public async Task<Result<Guid>> CreateLiveSessionAsync(
        CreateLiveSessionDto dto,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default)
    {
        var validation = await _createValidator.ValidateAsync(dto, ct);
        if (!validation.IsValid)
        {
            return Result<Guid>.Failure(Error.Validation("LiveSession.Validation", string.Join("; ", validation.Errors.Select(e => e.ErrorMessage))));
        }

        if (dto.CohortId == Guid.Empty)
            return Result<Guid>.Failure(Error.Validation("LiveSession.CohortRequired", "Kohort mütləq seçilməlidir."));

        var cohort = await _context.Cohorts
            .FirstOrDefaultAsync(c => c.Id == dto.CohortId && !c.IsDeleted, ct);

        if (cohort == null)
            return Result<Guid>.Failure(Error.NotFound("Kohort tapılmadı."));

        if (await GetScheduleAccessErrorAsync(cohort, currentUserId, isAdmin, ct) is { } createError)
            return Result<Guid>.Failure(createError);

        if (!LiveSessionUrlValidator.IsValidUrl(dto.MeetingUrl, out var meetingUrlError))
            return Result<Guid>.Failure(Error.Validation("LiveSession.InvalidMeetingUrl", meetingUrlError!));

        if (!LiveSessionUrlValidator.IsValidUrl(dto.RecordingUrl, out var recUrlError))
            return Result<Guid>.Failure(Error.Validation("LiveSession.InvalidRecordingUrl", recUrlError!));

        string? roomName = null;
        string? meetingUrl = dto.MeetingUrl;

        if (_liveRoomProvider.IsEnabled)
        {
            roomName = $"pragma-{cohort.Id.ToString()[..8]}-{DateTime.UtcNow.Ticks}";
            var expireAt = dto.ScheduledStartUtc.AddMinutes(dto.DurationMinutes + 180);
            var roomResult = await _liveRoomProvider.CreateRoomAsync(roomName, expireAt, ct);

            if (roomResult.IsSuccess)
            {
                roomName = roomResult.Value.RoomName;
                meetingUrl = roomResult.Value.Url;
            }
            else
            {
                _logger.LogWarning("Daily.co otağı yaradıla bilmədi. Fallback keçid linki yoxlanılır: {Error}", roomResult.Error.Message);
                if (string.IsNullOrWhiteSpace(meetingUrl))
                {
                    return Result<Guid>.Failure(Error.Failure("LiveSession.RoomCreationFailed",
                        $"Daily.co otaq yaradıla bilmədi və alternativ keçid linki qeyd edilməyib: {roomResult.Error.Message}"));
                }
            }
        }
        else
        {
            if (string.IsNullOrWhiteSpace(meetingUrl))
            {
                return Result<Guid>.Failure(Error.Validation("LiveSession.MeetingUrlRequired",
                    "Daily.co inteqrasiyası aktiv olmadıqda təhlükəsiz keçid linki (MeetingUrl) daxil edilməlidir."));
            }
        }

        var session = new LiveSession
        {
            CohortId = dto.CohortId,
            Title = dto.Title.Trim(),
            ScheduledStartUtc = dto.ScheduledStartUtc,
            DurationMinutes = dto.DurationMinutes,
            Status = LiveSessionStatus.Scheduled,
            RoomName = roomName,
            MeetingUrl = meetingUrl,
            RecordingUrl = dto.RecordingUrl
        };

        _context.LiveSessions.Add(session);

        var studentIds = await _context.CohortEnrollments
            .AsNoTracking()
            .Where(ce => ce.CohortId == dto.CohortId && ce.Status != CohortEnrollmentStatus.Dropped && !ce.IsDeleted)
            .Select(ce => ce.StudentId)
            .ToListAsync(ct);

        var title = "Yeni canlı dərs planlaşdırıldı";
        var message = $"{cohort.Name} qrupunda \"{session.Title}\" adlı canlı dərs planlaşdırıldı.";
        var targetUrl = $"/portal/index.html#groups/{cohort.Id}";

        if (_notificationService == null)
        {
            foreach (var studentId in studentIds)
            {
                _context.Notifications.Add(new Notification
                {
                    UserId = studentId,
                    Title = title,
                    Message = message,
                    TargetUrl = targetUrl
                });
            }
        }

        await _context.SaveChangesAsync(ct);
        await DispatchLiveNotificationsAsync(studentIds, title, message, targetUrl, ct);
        return Result<Guid>.Success(session.Id);
    }

    public async Task<Result> UpdateLiveSessionAsync(
        Guid id,
        UpdateLiveSessionDto dto,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default)
    {
        var validation = await _updateValidator.ValidateAsync(dto, ct);
        if (!validation.IsValid)
        {
            return Result.Failure(Error.Validation("LiveSession.Validation", string.Join("; ", validation.Errors.Select(e => e.ErrorMessage))));
        }

        var session = await _context.LiveSessions
            .Include(s => s.Cohort)
            .FirstOrDefaultAsync(s => s.Id == id && !s.IsDeleted, ct);

        if (session == null || session.Cohort == null)
            return Result.Failure(Error.NotFound("Canlı dərs tapılmadı."));

        if (await GetScheduleAccessErrorAsync(session.Cohort, currentUserId, isAdmin, ct) is { } updateError)
            return Result.Failure(updateError);

        var newStartUtc = CreateLiveSessionValidator.EnsureUtc(dto.ScheduledStartUtc);
        var existingStartUtc = CreateLiveSessionValidator.EnsureUtc(session.ScheduledStartUtc);
        var isStartTimeChanged = Math.Abs((newStartUtc - existingStartUtc).TotalSeconds) > 1;
        var effectiveStatus = ResolveEffectiveStatus(session, DateTime.UtcNow);

        if (effectiveStatus == LiveSessionStatus.Scheduled && isStartTimeChanged && newStartUtc < DateTime.UtcNow.AddMinutes(-2))
        {
            return Result.Failure(Error.Validation("LiveSession.Validation", "Canlı dərs keçmiş vaxta planlaşdırıla bilməz."));
        }

        if (!LiveSessionUrlValidator.IsValidUrl(dto.MeetingUrl, out var meetingUrlError))
            return Result.Failure(Error.Validation("LiveSession.InvalidMeetingUrl", meetingUrlError!));

        if (!LiveSessionUrlValidator.IsValidUrl(dto.RecordingUrl, out var recUrlError))
            return Result.Failure(Error.Validation("LiveSession.InvalidRecordingUrl", recUrlError!));

        session.Title = dto.Title.Trim();
        session.ScheduledStartUtc = dto.ScheduledStartUtc;
        session.DurationMinutes = dto.DurationMinutes;
        if (!string.IsNullOrWhiteSpace(dto.MeetingUrl))
        {
            session.MeetingUrl = dto.MeetingUrl;
        }
        if (!string.IsNullOrWhiteSpace(dto.RecordingUrl))
        {
            session.RecordingUrl = dto.RecordingUrl;
        }

        await _context.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result> CancelLiveSessionAsync(
        Guid id,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default)
    {
        var session = await _context.LiveSessions
            .Include(s => s.Cohort)
            .FirstOrDefaultAsync(s => s.Id == id && !s.IsDeleted, ct);

        if (session == null || session.Cohort == null)
            return Result.Failure(Error.NotFound("Canlı dərs tapılmadı."));

        if (await GetScheduleAccessErrorAsync(session.Cohort, currentUserId, isAdmin, ct) is { } cancelError)
            return Result.Failure(cancelError);

        session.Status = LiveSessionStatus.Cancelled;
        await _context.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result> DeleteLiveSessionAsync(
        Guid id,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default)
    {
        var session = await _context.LiveSessions
            .Include(s => s.Cohort)
            .FirstOrDefaultAsync(s => s.Id == id && !s.IsDeleted, ct);

        if (session == null || session.Cohort == null)
            return Result.Failure(Error.NotFound("Canlı dərs tapılmadı."));

        if (await GetScheduleAccessErrorAsync(session.Cohort, currentUserId, isAdmin, ct) is { } deleteError)
            return Result.Failure(deleteError);

        if (ResolveEffectiveStatus(session, DateTime.UtcNow) == LiveSessionStatus.Live)
            return Result.Failure(Error.Validation("LiveSession.CannotDeleteLive", "Hazırda canlı gedən dərs silinə bilməz."));

        session.MarkDeleted();
        await _context.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result<JoinLiveSessionResponseDto>> JoinLiveSessionAsync(
        Guid id,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default)
    {
        var session = await _context.LiveSessions
            .Include(s => s.Cohort)
            .FirstOrDefaultAsync(s => s.Id == id && !s.IsDeleted, ct);

        if (session == null || session.Cohort == null)
            return Result<JoinLiveSessionResponseDto>.Failure(Error.NotFound("Canlı dərs tapılmadı."));

        var now = DateTime.UtcNow;
        await MarkStaleLiveSessionsAsEndedAsync(session.CohortId, now, ct);

        if (session.Status == LiveSessionStatus.Cancelled)
            return Result<JoinLiveSessionResponseDto>.Failure(Error.Failure("LiveSession.Cancelled", "Bu dərs ləğv edilib."));

        if (session.Status == LiveSessionStatus.Ended)
            return Result<JoinLiveSessionResponseDto>.Failure(Error.Failure("LiveSession.Ended", "Bu dərs artıq başa çatıb."));

        var isTeacher = await IsCohortHostAsync(session.Cohort, currentUserId, ct);
        if (isAdmin && !isTeacher)
            return Result<JoinLiveSessionResponseDto>.Failure(Error.Forbidden("LiveSession.AdminCannotJoin",
                "Admin canlı dərsə qoşulmur, yalnız idarə edir. Dərsə qrupun müəllimi və tələbələri qoşulur."));

        var isOwner = isTeacher;

        if (!isOwner)
        {
            var isEnrolled = await _context.CohortEnrollments
                .AsNoTracking()
                .AnyAsync(ce => ce.CohortId == session.CohortId && ce.StudentId == currentUserId && ce.Status != CohortEnrollmentStatus.Dropped && !ce.IsDeleted, ct);

            if (!isEnrolled)
                return Result<JoinLiveSessionResponseDto>.Failure(Error.Forbidden("Bu qrupa daxil deyilsiniz və ya qrupdan xaric edilmisiniz."));

            if (session.Status != LiveSessionStatus.Live)
            {
                return Result<JoinLiveSessionResponseDto>.Failure(Error.Forbidden("LiveSession.TeacherNotJoined",
                    "Müəllim hələ dərsə qoşulmayıb."));
            }
        }
        else
        {
            if (session.Status == LiveSessionStatus.Scheduled)
            {
                var hasOtherLive = await _context.LiveSessions
                    .AnyAsync(s => s.CohortId == session.CohortId && s.Id != session.Id && s.Status == LiveSessionStatus.Live && !s.IsDeleted, ct);
                if (hasOtherLive)
                {
                    return Result<JoinLiveSessionResponseDto>.Failure(Error.Conflict("LiveSession.AlreadyLiveInCohort",
                        "Bu qrupda artıq aktiv canlı dərs mövcuddur."));
                }

                session.Status = LiveSessionStatus.Live;
                session.StartedAtUtc ??= now;
                session.LastHeartbeatUtc = now;
                await _context.SaveChangesAsync(ct);
            }
        }

        return await BuildJoinResponseAsync(session, currentUserId, isOwner, ct);
    }

    private async Task<Result<JoinLiveSessionResponseDto>> BuildJoinResponseAsync(
        LiveSession session,
        Guid currentUserId,
        bool isOwner,
        CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(session.RoomName) && _liveRoomProvider.IsEnabled && _liveRoomProvider.SupportsPrebuiltEmbed)
        {
            var baseTime = session.StartedAtUtc ?? session.ScheduledStartUtc;
            var tokenExp = baseTime.AddMinutes(session.DurationMinutes + 60);
            var participant = await BuildParticipantAsync(currentUserId, ct);
            var canModerate = await CanModerateAsync(currentUserId, isOwner, ct);

            var tokenResult = await _liveRoomProvider.CreateMeetingTokenAsync(
                session.RoomName,
                canModerate,
                tokenExp,
                ct,
                participant);

            if (tokenResult.IsSuccess)
            {
                if (string.Equals(tokenResult.Value.Provider, "JaaS", StringComparison.OrdinalIgnoreCase))
                {
                    return Result<JoinLiveSessionResponseDto>.Success(new JoinLiveSessionResponseDto(
                        Token: tokenResult.Value.Token,
                        MeetingUrl: tokenResult.Value.MeetingUrl,
                        IsDailyPrebuilt: false,
                        IsOwner: isOwner,
                        ValidUntilUtc: tokenExp,
                        Provider: tokenResult.Value.Provider,
                        Domain: tokenResult.Value.Domain,
                        RoomName: tokenResult.Value.RoomName,
                        AppId: tokenResult.Value.AppId,
                        SessionId: session.Id
                    ));
                }

                var token = tokenResult.Value.Token;
                var baseMeetingUrl = session.MeetingUrl ?? $"https://api.daily.co/{session.RoomName}";
                var delimiter = baseMeetingUrl.Contains('?') ? "&" : "?";
                var prebuiltMeetingUrl = $"{baseMeetingUrl}{delimiter}t={Uri.EscapeDataString(token)}";

                return Result<JoinLiveSessionResponseDto>.Success(new JoinLiveSessionResponseDto(
                    Token: token,
                    MeetingUrl: prebuiltMeetingUrl,
                    IsDailyPrebuilt: true,
                    IsOwner: isOwner,
                    ValidUntilUtc: tokenExp,
                    SessionId: session.Id
                ));
            }

            _logger.LogWarning("Canlı dərs meeting tokeni yaradıla bilmədi. Fallback linkə yönləndirilir.");
        }

        if (string.IsNullOrWhiteSpace(session.MeetingUrl))
        {
            return Result<JoinLiveSessionResponseDto>.Failure(Error.Failure("LiveSession.NoMeetingUrl",
                "Dərs üçün qoşulma linki mövcud deyil."));
        }

        return Result<JoinLiveSessionResponseDto>.Success(new JoinLiveSessionResponseDto(
            Token: null,
            MeetingUrl: session.MeetingUrl,
            IsDailyPrebuilt: false,
            IsOwner: isOwner,
            ValidUntilUtc: null,
            SessionId: session.Id
        ));
    }

    public async Task<Result<JoinLiveSessionResponseDto>> StartNowAsync(
        Guid cohortId,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default)
    {
        var cohort = await _context.Cohorts
            .FirstOrDefaultAsync(c => c.Id == cohortId && !c.IsDeleted, ct);

        if (cohort == null)
            return Result<JoinLiveSessionResponseDto>.Failure(Error.NotFound("Kohort tapılmadı."));

        var isHost = await IsCohortHostAsync(cohort, currentUserId, ct);
        if (isAdmin && !isHost)
            return Result<JoinLiveSessionResponseDto>.Failure(Error.Forbidden("LiveSession.AdminCannotJoin",
                "Admin canlı dərsə qoşulmur, yalnız idarə edir. Dərsə qrupun müəllimi və tələbələri qoşulur."));

        if (!isHost)
            return Result<JoinLiveSessionResponseDto>.Failure(Error.Forbidden("Canlı dərsi yalnız qrupun müəllimi və ya kursun təsdiqlənmiş instruktoru başlada bilər."));

        var now = DateTime.UtcNow;
        await MarkStaleLiveSessionsAsEndedAsync(cohortId, now, ct);

        var existingLive = await _context.LiveSessions
            .FirstOrDefaultAsync(s => s.CohortId == cohortId && s.Status == LiveSessionStatus.Live && !s.IsDeleted, ct);

        if (existingLive != null)
        {
            existingLive.LastHeartbeatUtc = now;
            await _context.SaveChangesAsync(ct);
            return await BuildJoinResponseAsync(existingLive, currentUserId, isOwner: true, ct);
        }

        string roomName = $"pragma-instant-{cohort.Id.ToString()[..8]}-{now.Ticks}";
        string meetingUrl = $"https://meet.jit.si/{roomName}";

        if (_liveRoomProvider.IsEnabled)
        {
            var expireAt = now.AddMinutes(90 + 180);
            var roomResult = await _liveRoomProvider.CreateRoomAsync(roomName, expireAt, ct);
            if (!roomResult.IsSuccess)
            {
                return Result<JoinLiveSessionResponseDto>.Failure(Error.Failure("LiveSession.RoomCreationFailed",
                    $"Canlı dərs otağı yaradıla bilmədi: {roomResult.Error.Message}"));
            }
            roomName = roomResult.Value.RoomName;
            meetingUrl = roomResult.Value.Url;
        }

        var session = new LiveSession
        {
            CohortId = cohortId,
            Title = $"{cohort.Name} · {now:dd.MM.yyyy}",
            ScheduledStartUtc = now,
            DurationMinutes = 90,
            Status = LiveSessionStatus.Live,
            IsInstant = true,
            StartedAtUtc = now,
            LastHeartbeatUtc = now,
            RoomName = roomName,
            MeetingUrl = meetingUrl
        };

        _context.LiveSessions.Add(session);

        try
        {
            await _context.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            _context.LiveSessions.Remove(session);
            var concurrentLive = await _context.LiveSessions
                .FirstOrDefaultAsync(s => s.CohortId == cohortId && s.Status == LiveSessionStatus.Live && !s.IsDeleted, ct);
            if (concurrentLive != null)
            {
                return await BuildJoinResponseAsync(concurrentLive, currentUserId, isOwner: true, ct);
            }
            throw;
        }

        return await BuildJoinResponseAsync(session, currentUserId, isOwner: true, ct);
    }

    public async Task<Result> StartLiveSessionAsync(
        Guid id,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default)
    {
        var session = await _context.LiveSessions
            .Include(s => s.Cohort)
            .FirstOrDefaultAsync(s => s.Id == id && !s.IsDeleted, ct);

        if (session == null || session.Cohort == null)
            return Result.Failure(Error.NotFound("Canlı dərs tapılmadı."));

        if (await GetScheduleAccessErrorAsync(session.Cohort, currentUserId, isAdmin, ct) is { } startError)
            return Result.Failure(startError);

        var now = DateTime.UtcNow;
        await MarkStaleLiveSessionsAsEndedAsync(session.CohortId, now, ct);

        if (session.Status == LiveSessionStatus.Ended || session.Status == LiveSessionStatus.Cancelled)
            return Result.Failure(Error.Validation("LiveSession.InvalidStatus", "Bitmiş və ya ləğv edilmiş dərs başladıla bilməz."));

        if (session.Status == LiveSessionStatus.Live)
            return Result.Success();

        var hasOtherLive = await _context.LiveSessions
            .AnyAsync(s => s.CohortId == session.CohortId && s.Id != id && s.Status == LiveSessionStatus.Live && !s.IsDeleted, ct);

        if (hasOtherLive)
            return Result.Failure(Error.Conflict("LiveSession.AlreadyLiveInCohort", "Bu qrupda artıq aktiv canlı dərs mövcuddur."));

        session.Status = LiveSessionStatus.Live;
        session.StartedAtUtc ??= now;
        session.LastHeartbeatUtc = now;

        await _context.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result> HeartbeatAsync(
        Guid id,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default)
    {
        var session = await _context.LiveSessions
            .Include(s => s.Cohort)
            .FirstOrDefaultAsync(s => s.Id == id && !s.IsDeleted, ct);

        if (session == null || session.Cohort == null)
            return Result.Failure(Error.NotFound("Canlı dərs tapılmadı."));

        if (!isAdmin && !await IsCohortHostAsync(session.Cohort, currentUserId, ct))
            return Result.Failure(Error.Forbidden("Heartbeat yalnız qrupun müəllimi və ya admin tərəfindən göndərilə bilər."));

        if (session.Status != LiveSessionStatus.Live)
            return Result.Failure(Error.Validation("LiveSession.NotLive", "Yalnız aktiv canlı dərs üçün heartbeat göndərilə bilər."));

        session.LastHeartbeatUtc = DateTime.UtcNow;
        await _context.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result> EndLiveSessionAsync(
        Guid id,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default)
    {
        var session = await _context.LiveSessions
            .Include(s => s.Cohort)
            .FirstOrDefaultAsync(s => s.Id == id && !s.IsDeleted, ct);

        if (session == null || session.Cohort == null)
            return Result.Failure(Error.NotFound("Canlı dərs tapılmadı."));

        if (!isAdmin && !await IsCohortHostAsync(session.Cohort, currentUserId, ct))
            return Result.Failure(Error.Forbidden("Dərsi yalnız qrupun müəllimi və ya admin bitirə bilər."));

        if (session.Status == LiveSessionStatus.Ended)
            return Result.Success();

        if (session.Status == LiveSessionStatus.Cancelled)
            return Result.Failure(Error.Validation("LiveSession.Cancelled", "Ləğv edilmiş dərs bitirilə bilməz."));

        session.Status = LiveSessionStatus.Ended;
        session.EndedAtUtc = DateTime.UtcNow;
        await _context.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result<CohortLiveStatusDto>> GetCohortLiveStatusAsync(
        Guid cohortId,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default)
    {
        var cohort = await _context.Cohorts
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == cohortId && !c.IsDeleted, ct);

        if (cohort == null)
            return Result<CohortLiveStatusDto>.Failure(Error.NotFound("Kohort tapılmadı."));

        var isTeacher = await IsCohortHostAsync(cohort, currentUserId, ct);
        var isEnrolled = !isAdmin && !isTeacher && await _context.CohortEnrollments
            .AsNoTracking()
            .AnyAsync(ce => ce.CohortId == cohortId && ce.StudentId == currentUserId && ce.Status != CohortEnrollmentStatus.Dropped && !ce.IsDeleted, ct);

        if (!isAdmin && !isTeacher && !isEnrolled)
            return Result<CohortLiveStatusDto>.Failure(Error.Forbidden("Bu qrupun canlı vəziyyətini görmək icazəniz yoxdur."));

        var now = DateTime.UtcNow;
        await MarkStaleLiveSessionsAsEndedAsync(cohortId, now, ct);

        var activeLive = await _context.LiveSessions
            .AsNoTracking()
            .Where(s => s.CohortId == cohortId && s.Status == LiveSessionStatus.Live && !s.IsDeleted)
            .Select(s => new { s.Id, s.StartedAtUtc })
            .FirstOrDefaultAsync(ct);

        string? teacherName = null;
        if (activeLive != null && _userLookupService != null)
        {
            var teacher = await _userLookupService.GetUserByIdAsync(cohort.TeacherId, ct);
            teacherName = teacher?.FullName;
        }

        return Result<CohortLiveStatusDto>.Success(new CohortLiveStatusDto(
            IsLive: activeLive != null,
            SessionId: activeLive?.Id,
            StartedAtUtc: activeLive?.StartedAtUtc,
            TeacherName: teacherName
        ));
    }

    public async Task<Result> SyncRecordingAsync(
        Guid id,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default)
    {
        var session = await _context.LiveSessions
            .Include(s => s.Cohort)
            .FirstOrDefaultAsync(s => s.Id == id && !s.IsDeleted, ct);

        if (session == null || session.Cohort == null)
            return Result.Failure(Error.NotFound("Canlı dərs tapılmadı."));

        if (!isAdmin && session.Cohort.TeacherId != currentUserId)
            return Result.Failure(Error.Forbidden("Video qeydi yalnız qrupun müəllimi və ya admin sinxronlaşdıra bilər."));

        if (!string.IsNullOrWhiteSpace(session.RoomName) && _liveRoomProvider.IsEnabled)
        {
            var recordingsResult = await _liveRoomProvider.GetRecordingsAsync(session.RoomName, ct);
            if (recordingsResult.IsSuccess && recordingsResult.Value.Count > 0)
            {
                var latestRec = recordingsResult.Value
                    .OrderByDescending(r => r.CreatedAtUtc ?? DateTime.MinValue)
                    .First();

                session.RecordingId = latestRec.Id;
                session.Status = LiveSessionStatus.Ended;

                var studentIds = await _context.CohortEnrollments
                    .AsNoTracking()
                    .Where(ce => ce.CohortId == session.CohortId && !ce.IsDeleted)
                    .Select(ce => ce.StudentId)
                    .ToListAsync(ct);

                var title = "Dərs qeydi hazırdır";
                var message = $"\"{session.Title}\" canlı dərsinin video qeydi artıq izlənilə bilər.";
                var targetUrl = $"/portal/index.html#groups/{session.CohortId}";

                if (_notificationService == null)
                {
                    foreach (var studentId in studentIds)
                    {
                        _context.Notifications.Add(new Notification
                        {
                            UserId = studentId,
                            Title = title,
                            Message = message,
                            TargetUrl = targetUrl
                        });
                    }
                }

                await _context.SaveChangesAsync(ct);
                await DispatchLiveNotificationsAsync(studentIds, title, message, targetUrl, ct);
                return Result.Success();
            }
        }

        if (!string.IsNullOrWhiteSpace(session.RecordingUrl))
        {
            session.Status = LiveSessionStatus.Ended;
            await _context.SaveChangesAsync(ct);
            return Result.Success();
        }

        return Result.Failure(Error.NotFound("LiveSession.NoRecordings",
            "Bu dərs üçün hələlik tamamlanmış video qeyd tapılmadı."));
    }

    public async Task<Result<LiveSessionPlaybackDto>> GetPlaybackUrlAsync(
        Guid id,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default)
    {
        var session = await _context.LiveSessions
            .AsNoTracking()
            .Include(s => s.Cohort)
            .FirstOrDefaultAsync(s => s.Id == id && !s.IsDeleted, ct);

        if (session == null || session.Cohort == null)
            return Result<LiveSessionPlaybackDto>.Failure(Error.NotFound("Canlı dərs tapılmadı."));

        var isTeacher = session.Cohort.TeacherId == currentUserId;
        var isEnrolled = !isAdmin && !isTeacher && await _context.CohortEnrollments
            .AsNoTracking()
            .AnyAsync(ce => ce.CohortId == session.CohortId && ce.StudentId == currentUserId && ce.Status != CohortEnrollmentStatus.Dropped && !ce.IsDeleted, ct);

        if (!isAdmin && !isTeacher && !isEnrolled)
            return Result<LiveSessionPlaybackDto>.Failure(Error.Forbidden("Bu qeydi izləmək icazəniz yoxdur."));

        if (!string.IsNullOrWhiteSpace(session.RecordingId) && _liveRoomProvider.IsEnabled)
        {
            var linkResult = await _liveRoomProvider.GetRecordingAccessLinkAsync(session.RecordingId, 3600, ct);
            if (linkResult.IsSuccess)
            {
                return Result<LiveSessionPlaybackDto>.Success(new LiveSessionPlaybackDto(
                    PlaybackUrl: linkResult.Value.DownloadUrl,
                    IsTemporary: true,
                    ExpiresAtUtc: linkResult.Value.ExpireAtUtc
                ));
            }
        }

        if (!string.IsNullOrWhiteSpace(session.RecordingUrl))
        {
            return Result<LiveSessionPlaybackDto>.Success(new LiveSessionPlaybackDto(
                PlaybackUrl: session.RecordingUrl,
                IsTemporary: false,
                ExpiresAtUtc: null
            ));
        }

        return Result<LiveSessionPlaybackDto>.Failure(Error.NotFound("LiveSession.NoPlaybackUrl",
            "Bu dərs üçün video qeyd linki mövcud deyil."));
    }

    private async Task DispatchLiveNotificationsAsync(
        IReadOnlyCollection<Guid> studentIds,
        string title,
        string message,
        string targetUrl,
        CancellationToken ct)
    {
        if (_notificationService == null || studentIds.Count == 0)
            return;

        var dtos = studentIds.Select(studentId => new CreateNotificationDto(
            UserId: studentId,
            Title: title,
            Message: message,
            Type: NotificationType.System,
            TargetUrl: targetUrl));

        try
        {
            await _notificationService.CreateNotificationsAsync(dtos, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Canlı dərs bildirişləri yaradılarkən xəta baş verdi.");
        }
    }
}
