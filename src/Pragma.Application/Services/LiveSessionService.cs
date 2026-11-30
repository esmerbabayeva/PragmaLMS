using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.LiveSession;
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

    public LiveSessionService(
        IAppDbContext context,
        ICurrentUserService currentUserService,
        ICourseAccessService accessService,
        ILiveRoomProvider liveRoomProvider,
        ILogger<LiveSessionService> logger,
        IUserLookupService? userLookupService = null,
        IValidator<CreateLiveSessionDto>? createValidator = null,
        IValidator<UpdateLiveSessionDto>? updateValidator = null)
    {
        _context = context;
        _currentUserService = currentUserService;
        _accessService = accessService;
        _liveRoomProvider = liveRoomProvider;
        _logger = logger;
        _userLookupService = userLookupService;
        _createValidator = createValidator ?? new CreateLiveSessionValidator();
        _updateValidator = updateValidator ?? new UpdateLiveSessionValidator();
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
        var meetingUrl = $"https://meet.jit.si/{roomName}";

        return Result<LiveSessionDto>.Success(new LiveSessionDto(
            lesson.Id,
            lesson.Title,
            roomName,
            meetingUrl,
            isInstructor
        ));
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

        var sessions = await _context.LiveSessions
            .AsNoTracking()
            .Include(s => s.Cohort)
            .Where(s => activeCohortIds.Contains(s.CohortId) && !s.IsDeleted)
            .OrderBy(s => s.ScheduledStartUtc)
            .ToListAsync(ct);

        var now = DateTime.UtcNow;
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

        var sessions = await _context.LiveSessions
            .AsNoTracking()
            .Where(s => s.CohortId == cohortId && !s.IsDeleted)
            .OrderBy(s => s.ScheduledStartUtc)
            .ToListAsync(ct);

        var now = DateTime.UtcNow;
        var isOwner = isAdmin || isTeacher;
        var resultList = sessions.Select(s => MapToDetailDto(s, cohort.Name, isOwner, now)).ToList();

        return Result<IReadOnlyList<LiveSessionDetailDto>>.Success(resultList);
    }

    private static LiveSessionDetailDto MapToDetailDto(LiveSession s, string cohortName, bool isOwner, DateTime now)
    {
        var effectiveStatus = ResolveEffectiveStatus(s, now);
        var windowStart = s.ScheduledStartUtc.AddMinutes(-10);
        var windowEnd = s.ScheduledStartUtc.AddMinutes(s.DurationMinutes);
        var isJoinable = effectiveStatus != LiveSessionStatus.Cancelled
            && effectiveStatus != LiveSessionStatus.Ended
            && (isOwner || (now >= windowStart && now <= windowEnd));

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
        var effectiveStatus = ResolveEffectiveStatus(session, now);
        var windowStart = session.ScheduledStartUtc.AddMinutes(-10);
        var windowEnd = session.ScheduledStartUtc.AddMinutes(session.DurationMinutes);
        bool isJoinable = (effectiveStatus != LiveSessionStatus.Cancelled && effectiveStatus != LiveSessionStatus.Ended) &&
            ((isAdmin || isTeacher) || (now >= windowStart && now <= windowEnd));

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

        var sessionEnd = session.ScheduledStartUtc.AddMinutes(session.DurationMinutes);
        if (session.Status == LiveSessionStatus.Ended || nowUtc > sessionEnd)
        {
            return LiveSessionStatus.Ended;
        }

        var windowStart = session.ScheduledStartUtc.AddMinutes(-10);
        if (session.Status == LiveSessionStatus.Live || (nowUtc >= windowStart && nowUtc <= sessionEnd))
        {
            return LiveSessionStatus.Live;
        }

        return LiveSessionStatus.Scheduled;
    }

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

        if (!isAdmin && cohort.TeacherId != currentUserId)
            return Result<Guid>.Failure(Error.Forbidden("Canlı dərsi yalnız kohortun müəllimi və ya admin təyin edə bilər."));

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

        foreach (var studentId in studentIds)
        {
            _context.Notifications.Add(new Notification
            {
                UserId = studentId,
                Title = "Yeni canlı dərs planlaşdırıldı",
                Message = $"{cohort.Name} qrupunda \"{session.Title}\" adlı canlı dərs planlaşdırıldı.",
                TargetUrl = $"/portal/index.html?view=courseHome"
            });
        }

        await _context.SaveChangesAsync(ct);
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

        if (!isAdmin && session.Cohort.TeacherId != currentUserId)
            return Result.Failure(Error.Forbidden("Dərs məlumatlarını yalnız qrupun müəllimi və ya admin dəyişə bilər."));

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

        if (!isAdmin && session.Cohort.TeacherId != currentUserId)
            return Result.Failure(Error.Forbidden("Dərsi yalnız qrupun müəllimi və ya admin ləğv edə bilər."));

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

        if (!isAdmin && session.Cohort.TeacherId != currentUserId)
            return Result.Failure(Error.Forbidden("Dərsi yalnız qrupun müəllimi və ya admin silə bilər."));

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

        if (session.Status == LiveSessionStatus.Cancelled)
            return Result<JoinLiveSessionResponseDto>.Failure(Error.Failure("LiveSession.Cancelled", "Bu dərs ləğv edilib."));

        if (session.Status == LiveSessionStatus.Ended)
            return Result<JoinLiveSessionResponseDto>.Failure(Error.Failure("LiveSession.Ended", "Bu dərs artıq başa çatıb."));

        var isTeacher = session.Cohort.TeacherId == currentUserId;
        var isOwner = isAdmin || isTeacher;

        var now = DateTime.UtcNow;
        var sessionEnd = session.ScheduledStartUtc.AddMinutes(session.DurationMinutes);
        if (now > sessionEnd)
        {
            return Result<JoinLiveSessionResponseDto>.Failure(Error.Forbidden("LiveSession.Ended", "Bu dərsin vaxtı bitib."));
        }

        if (!isOwner)
        {
            var isEnrolled = await _context.CohortEnrollments
                .AsNoTracking()
                .AnyAsync(ce => ce.CohortId == session.CohortId && ce.StudentId == currentUserId && ce.Status != CohortEnrollmentStatus.Dropped && !ce.IsDeleted, ct);

            if (!isEnrolled)
                return Result<JoinLiveSessionResponseDto>.Failure(Error.Forbidden("Bu qrupa daxil deyilsiniz və ya qrupdan xaric edilmisiniz."));

            var windowStart = session.ScheduledStartUtc.AddMinutes(-10);
            if (now < windowStart)
            {
                return Result<JoinLiveSessionResponseDto>.Failure(Error.Forbidden("LiveSession.OutsideWindow",
                    "Dərsə yalnız başlamazdan 10 dəqiqə əvvəl və dərs müddətində qoşula bilərsiniz."));
            }
        }
        else
        {
            var teacherWindowStart = session.ScheduledStartUtc.AddMinutes(-60);
            if (now < teacherWindowStart)
            {
                return Result<JoinLiveSessionResponseDto>.Failure(Error.Forbidden("LiveSession.OutsideWindow",
                    "Müəllim dərsin otağına yalnız başlamazdan 60 dəqiqə əvvəl və dərs müddətində daxil ola bilər."));
            }
        }

        if (!string.IsNullOrWhiteSpace(session.RoomName) && _liveRoomProvider.IsEnabled && _liveRoomProvider.SupportsPrebuiltEmbed)
        {
            var tokenExp = session.ScheduledStartUtc.AddMinutes(session.DurationMinutes + 60);
            LiveMeetingParticipant? participant = null;
            if (_userLookupService != null)
            {
                var userInfo = await _userLookupService.GetUserByIdAsync(currentUserId, ct);
                if (userInfo != null)
                {
                    participant = new LiveMeetingParticipant(
                        userInfo.Id.ToString(),
                        userInfo.FullName,
                        userInfo.Email);
                }
            }

            var tokenResult = await _liveRoomProvider.CreateMeetingTokenAsync(
                session.RoomName,
                isOwner,
                tokenExp,
                ct,
                participant);

            if (tokenResult.IsSuccess)
            {
                if (session.Status == LiveSessionStatus.Scheduled)
                {
                    session.Status = LiveSessionStatus.Live;
                    await _context.SaveChangesAsync(ct);
                }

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
                        AppId: tokenResult.Value.AppId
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
                    ValidUntilUtc: tokenExp
                ));
            }

            _logger.LogWarning("Canlı dərs meeting tokeni yaradıla bilmədi. Fallback linkə yönləndirilir.");
        }

        if (string.IsNullOrWhiteSpace(session.MeetingUrl))
        {
            return Result<JoinLiveSessionResponseDto>.Failure(Error.Failure("LiveSession.NoMeetingUrl",
                "Dərs üçün qoşulma linki mövcud deyil."));
        }

        if (session.Status == LiveSessionStatus.Scheduled)
        {
            session.Status = LiveSessionStatus.Live;
            await _context.SaveChangesAsync(ct);
        }

        return Result<JoinLiveSessionResponseDto>.Success(new JoinLiveSessionResponseDto(
            Token: null,
            MeetingUrl: session.MeetingUrl,
            IsDailyPrebuilt: false,
            IsOwner: isOwner,
            ValidUntilUtc: null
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

                foreach (var studentId in studentIds)
                {
                    _context.Notifications.Add(new Notification
                    {
                        UserId = studentId,
                        Title = "Dərs qeydi hazırdır",
                        Message = $"\"{session.Title}\" canlı dərsinin video qeydi artıq izlənilə bilər.",
                        TargetUrl = $"/portal/index.html?view=courseHome"
                    });
                }

                await _context.SaveChangesAsync(ct);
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
}
