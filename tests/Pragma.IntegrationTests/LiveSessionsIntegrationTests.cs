using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.LiveSession;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Identity;
using Xunit;

namespace Pragma.IntegrationTests;

public class LiveSessionsIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;

    public LiveSessionsIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private async Task<string> LoginAsync(string email, string password)
    {
        var loginResponse = await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(email, password));
        loginResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var tokenResult = await loginResponse.Content.ReadFromJsonAsync<AuthResponseDto>();
        tokenResult.Should().NotBeNull();
        return tokenResult!.AccessToken;
    }

    private async Task<(Guid CohortId, Guid SessionId)> SeedCohortAndLiveSessionAsync(DateTime? scheduledStartUtc = null, Guid? courseInstructorId = null)
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<IAppDbContext>();

        var teacher = await context.Cohorts.Select(c => c.TeacherId).FirstOrDefaultAsync();
        var course = await context.Courses.FirstOrDefaultAsync();
        if (courseInstructorId is { } instructorId && course != null)
        {
            var suffix = Guid.NewGuid().ToString("N")[..8];
            course = new Course
            {
                Title = $"Foreign course {suffix}",
                Slug = $"foreign-course-{suffix}",
                CategoryId = course.CategoryId,
                InstructorId = instructorId,
                Status = CourseStatus.Published
            };
            context.Courses.Add(course);
        }

        var cohort = new Cohort
        {
            Name = $"Integration Test Cohort {Guid.NewGuid():N}",
            CourseId = course?.Id ?? Guid.NewGuid(),
            TeacherId = teacher != Guid.Empty ? teacher : Guid.NewGuid(),
            StartDate = DateTime.UtcNow.AddDays(-1),
            TotalHours = 40
        };
        context.Cohorts.Add(cohort);

        var session = new LiveSession
        {
            CohortId = cohort.Id,
            Title = "İnteqrasiya Canlı Dərsi",
            ScheduledStartUtc = scheduledStartUtc ?? DateTime.UtcNow.AddDays(1),
            DurationMinutes = 90,
            Status = LiveSessionStatus.Scheduled,
            MeetingUrl = "https://meet.google.com/test-meet-123"
        };
        context.LiveSessions.Add(session);

        await context.SaveChangesAsync();
        return (cohort.Id, session.Id);
    }

    [Fact]
    public async Task Student_AttemptingToCreateLiveSession_Returns403Forbidden()
    {
        // 1. Tələbə kimi daxil ol
        var studentToken = await LoginAsync("aytac@pragma.edu.az", CustomWebApplicationFactory.TestDefaultPassword);

        // 2. Canlı dərs yaratmağa cəhd et
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/live-sessions")
        {
            Content = JsonContent.Create(new CreateLiveSessionDto(
                CohortId: Guid.NewGuid(),
                Title: "Tələbənin icazəsiz dərsi",
                ScheduledStartUtc: DateTime.UtcNow.AddDays(1),
                DurationMinutes: 90,
                MeetingUrl: "https://meet.google.com/abc-defg-hij"
            ))
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);

        var response = await _client.SendAsync(request);

        // 3. 403 Forbidden olmalıdır (Tələbə canlı dərs yarada bilməz)
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Teacher_CreateLiveSession_WithInvalidUrl_Returns400BadRequest()
    {
        // 1. Müəllim kimi daxil ol
        var teacherToken = await LoginAsync("teacher@pragma.edu.az", CustomWebApplicationFactory.TestDefaultPassword);
        var (cohortId, _) = await SeedCohortAndLiveSessionAsync();

        // 2. Təhlükəsiz olmayan (javascript:/http:) link ilə cəhd et
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/live-sessions")
        {
            Content = JsonContent.Create(new CreateLiveSessionDto(
                CohortId: cohortId,
                Title: "Təhlükəli linkli dərs",
                ScheduledStartUtc: DateTime.UtcNow.AddDays(1),
                DurationMinutes: 90,
                MeetingUrl: "javascript:alert('xss')"
            ))
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        var response = await _client.SendAsync(request);

        // 3. 400 Bad Request olmalıdır
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task JoinLiveSession_WhenStudentOutside10MinutesWindow_Returns403Forbidden()
    {
        // 1. Dərs 2 saat sonraya planlaşdırılıb
        var (cohortId, sessionId) = await SeedCohortAndLiveSessionAsync(DateTime.UtcNow.AddHours(2));

        // Tələbəni həmin kohorta yaz
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var student = await userManager.FindByEmailAsync("aytac@pragma.edu.az");

            if (student != null)
            {
                var existing = await context.CohortEnrollments.FirstOrDefaultAsync(ce => ce.CohortId == cohortId && ce.StudentId == student.Id);
                if (existing == null)
                {
                    context.CohortEnrollments.Add(new CohortEnrollment
                    {
                        CohortId = cohortId,
                        StudentId = student.Id,
                        Status = CohortEnrollmentStatus.Enrolled
                    });
                    await context.SaveChangesAsync();
                }
            }
        }

        // 2. Tələbə kimi daxil ol
        var studentToken = await LoginAsync("aytac@pragma.edu.az", CustomWebApplicationFactory.TestDefaultPassword);

        // 3. Dərsə vaxtından tez qoşulmağa cəhd et
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/live-sessions/{sessionId}/join");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);

        var response = await _client.SendAsync(request);

        // 4. 403 Forbidden qaytarmalıdır (müəllim hələ dərsə qoşulmayıb)
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("LiveSession.TeacherNotJoined");
    }

    [Fact]
    public async Task LiveSessionEndpoints_NeverExposeSecretApiKeyOrInternalTokensInPublicJson()
    {
        // 1. Dərs detalları endpoint-i
        var (cohortId, sessionId) = await SeedCohortAndLiveSessionAsync();
        var teacherToken = await LoginAsync("teacher@pragma.edu.az", CustomWebApplicationFactory.TestDefaultPassword);

        var request = new HttpRequestMessage(HttpMethod.Get, $"/api/live-sessions/{sessionId}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        var response = await _client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var content = await response.Content.ReadAsStringAsync();

        // 2. Daily açarı və ya daxili həssas sirlər JSON içində heç vaxt görünməməlidir
        content.Should().NotContain("Daily:ApiKey");
        content.Should().NotContain("DAILY_API_KEY");
        content.Should().NotContain("SecretKey");
        content.Should().NotContain("Password");
    }

    [Fact]
    public async Task InstructorOfAnotherCourse_AttemptingToCreateUpdateCancelLiveSession_Returns403Forbidden()
    {
        var (cohortId, sessionId) = await SeedCohortAndLiveSessionAsync(courseInstructorId: Guid.NewGuid());
        var instructorToken = await LoginAsync("instructor@pragma.edu.az", CustomWebApplicationFactory.TestDefaultPassword);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", instructorToken);

        var createRes = await _client.PostAsJsonAsync("/api/live-sessions", new CreateLiveSessionDto(
            cohortId, "Instructor Session", DateTime.UtcNow.AddHours(2), 60, "https://meet.jit.si/pragma-test-1", null));
        createRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var updateRes = await _client.PutAsJsonAsync($"/api/live-sessions/{sessionId}", new UpdateLiveSessionDto(
            "Updated", DateTime.UtcNow.AddHours(3), 60, "https://meet.jit.si/pragma-test-2", null));
        updateRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var cancelRes = await _client.PostAsync($"/api/live-sessions/{sessionId}/cancel", null);
        cancelRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task OtherCohortTeacher_AttemptingToCreateUpdateCancelLiveSession_Returns403Forbidden()
    {
        var (cohortId, sessionId) = await SeedCohortAndLiveSessionAsync();

        string otherTeacherToken;
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var email = $"other_teacher_{Guid.NewGuid():N}@pragma.edu.az";
            var pw = CustomWebApplicationFactory.TestDefaultPassword;
            var user = new ApplicationUser
            {
                Email = email,
                UserName = email,
                FirstName = "Other",
                LastName = "Teacher",
                IsActive = true
            };
            (await userManager.CreateAsync(user, pw)).Succeeded.Should().BeTrue();
            await userManager.AddToRoleAsync(user, UserRoles.Teacher);
            otherTeacherToken = await LoginAsync(email, pw);
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", otherTeacherToken);

        var createRes = await _client.PostAsJsonAsync("/api/live-sessions", new CreateLiveSessionDto(
            cohortId, "Other Teacher Session", DateTime.UtcNow.AddHours(2), 60, "https://meet.jit.si/pragma-test-3", null));
        createRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var updateRes = await _client.PutAsJsonAsync($"/api/live-sessions/{sessionId}", new UpdateLiveSessionDto(
            "Updated", DateTime.UtcNow.AddHours(3), 60, "https://meet.jit.si/pragma-test-4", null));
        updateRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var cancelRes = await _client.PostAsync($"/api/live-sessions/{sessionId}/cancel", null);
        cancelRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task NonEnrolledStudent_AttemptingToJoinLiveSession_Returns403Forbidden()
    {
        var (_, sessionId) = await SeedCohortAndLiveSessionAsync();

        string outsiderToken;
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var email = $"outsider_{Guid.NewGuid():N}@pragma.edu.az";
            var pw = CustomWebApplicationFactory.TestDefaultPassword;
            var user = new ApplicationUser
            {
                Email = email,
                UserName = email,
                FirstName = "Outsider",
                LastName = "Student",
                IsActive = true
            };
            (await userManager.CreateAsync(user, pw)).Succeeded.Should().BeTrue();
            await userManager.AddToRoleAsync(user, UserRoles.Student);
            outsiderToken = await LoginAsync(email, pw);
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", outsiderToken);
        var joinRes = await _client.PostAsync($"/api/live-sessions/{sessionId}/join", null);
        joinRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Teacher_CreateLiveSession_WithPastStartTime_Returns400BadRequest()
    {
        var teacherToken = await LoginAsync("teacher@pragma.edu.az", CustomWebApplicationFactory.TestDefaultPassword);
        var (cohortId, _) = await SeedCohortAndLiveSessionAsync();

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/live-sessions")
        {
            Content = JsonContent.Create(new CreateLiveSessionDto(
                CohortId: cohortId,
                Title: "Keçmiş Dərs",
                ScheduledStartUtc: DateTime.UtcNow.AddMinutes(-10),
                DurationMinutes: 60,
                MeetingUrl: "https://meet.jit.si/past-test-api"
            ))
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        var response = await _client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task DeleteLiveSession_Endpoint_AllowsOwnerScheduled_BlocksLive_AndForbidsOtherTeacher()
    {
        var (cohortId, scheduledSessionId) = await SeedCohortAndLiveSessionAsync(DateTime.UtcNow.AddHours(3));
        Guid liveSessionId;
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            var liveSession = new LiveSession
            {
                CohortId = cohortId,
                Title = "Aktiv Canlı Dərs",
                ScheduledStartUtc = DateTime.UtcNow.AddMinutes(-5),
                DurationMinutes = 60,
                Status = LiveSessionStatus.Live,
                MeetingUrl = "https://meet.jit.si/live-delete-block"
            };
            context.LiveSessions.Add(liveSession);
            await context.SaveChangesAsync();
            liveSessionId = liveSession.Id;
        }

        var studentToken = await LoginAsync("aytac@pragma.edu.az", CustomWebApplicationFactory.TestDefaultPassword);
        var studentDel = new HttpRequestMessage(HttpMethod.Delete, $"/api/live-sessions/{scheduledSessionId}");
        studentDel.Headers.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);
        (await _client.SendAsync(studentDel)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var teacherToken = await LoginAsync("teacher@pragma.edu.az", CustomWebApplicationFactory.TestDefaultPassword);
        var liveDel = new HttpRequestMessage(HttpMethod.Delete, $"/api/live-sessions/{liveSessionId}");
        liveDel.Headers.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var liveDelRes = await _client.SendAsync(liveDel);
        liveDelRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await liveDelRes.Content.ReadAsStringAsync()).Should().Contain("LiveSession.CannotDeleteLive");

        var okDel = new HttpRequestMessage(HttpMethod.Delete, $"/api/live-sessions/{scheduledSessionId}");
        okDel.Headers.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var okDelRes = await _client.SendAsync(okDel);
        okDelRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var getDeleted = new HttpRequestMessage(HttpMethod.Get, $"/api/live-sessions/{scheduledSessionId}");
        getDeleted.Headers.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        (await _client.SendAsync(getDeleted)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetMyLiveSessions_ReturnsOnlyActiveCohortScheduledAndLiveSessions_AndExcludesDroppedAndOtherCohorts()
    {
        var (activeCohortId, scheduledSessionId) = await SeedCohortAndLiveSessionAsync(DateTime.UtcNow.AddHours(2));
        var (droppedCohortId, droppedSessionId) = await SeedCohortAndLiveSessionAsync(DateTime.UtcNow.AddHours(2));
        var (_, otherCohortSessionId) = await SeedCohortAndLiveSessionAsync(DateTime.UtcNow.AddHours(2));

        Guid courseId;
        Guid endedSessionId;
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var student = await userManager.FindByEmailAsync("aytac@pragma.edu.az");
            student.Should().NotBeNull();

            var activeCohort = await context.Cohorts.FirstAsync(c => c.Id == activeCohortId);
            courseId = activeCohort.CourseId;

            if (!await context.CohortEnrollments.AnyAsync(ce => ce.CohortId == activeCohortId && ce.StudentId == student!.Id))
            {
                context.CohortEnrollments.Add(new CohortEnrollment
                {
                    CohortId = activeCohortId,
                    StudentId = student!.Id,
                    Status = CohortEnrollmentStatus.Enrolled
                });
            }

            if (!await context.CohortEnrollments.AnyAsync(ce => ce.CohortId == droppedCohortId && ce.StudentId == student!.Id))
            {
                context.CohortEnrollments.Add(new CohortEnrollment
                {
                    CohortId = droppedCohortId,
                    StudentId = student!.Id,
                    Status = CohortEnrollmentStatus.Dropped
                });
            }

            var endedSession = new LiveSession
            {
                CohortId = activeCohortId,
                Title = "Bitmiş Canlı Dərs",
                ScheduledStartUtc = DateTime.UtcNow.AddHours(-3),
                DurationMinutes = 60,
                Status = LiveSessionStatus.Ended,
                MeetingUrl = "https://meet.google.com/ended-test"
            };
            context.LiveSessions.Add(endedSession);
            await context.SaveChangesAsync();
            endedSessionId = endedSession.Id;
        }

        var studentToken = await LoginAsync("aytac@pragma.edu.az", CustomWebApplicationFactory.TestDefaultPassword);
        var request = new HttpRequestMessage(HttpMethod.Get, $"/api/live-sessions/my?courseId={courseId}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);

        var response = await _client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var sessions = await response.Content.ReadFromJsonAsync<List<LiveSessionDetailDto>>();
        sessions.Should().NotBeNull();
        sessions!.Should().Contain(s => s.Id == scheduledSessionId && !string.IsNullOrWhiteSpace(s.CohortName));
        sessions.Should().NotContain(s => s.Id == droppedSessionId);
        sessions.Should().NotContain(s => s.Id == otherCohortSessionId);
        sessions.Should().NotContain(s => s.Id == endedSessionId);
    }

    [Fact]
    public async Task LiveSession_StartNow_Heartbeat_LiveStatus_End_AndGroupsEndpoints_WorkEndToEnd()
    {
        var (cohortId, _) = await SeedCohortAndLiveSessionAsync(DateTime.UtcNow.AddHours(3));
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var student = await userManager.FindByEmailAsync("aytac@pragma.edu.az");
            student.Should().NotBeNull();
            if (!await context.CohortEnrollments.AnyAsync(ce => ce.CohortId == cohortId && ce.StudentId == student!.Id))
            {
                context.CohortEnrollments.Add(new CohortEnrollment
                {
                    CohortId = cohortId,
                    StudentId = student!.Id,
                    Status = CohortEnrollmentStatus.Enrolled
                });
                await context.SaveChangesAsync();
            }
        }

        var teacherToken = await LoginAsync("teacher@pragma.edu.az", CustomWebApplicationFactory.TestDefaultPassword);
        var studentToken = await LoginAsync("aytac@pragma.edu.az", CustomWebApplicationFactory.TestDefaultPassword);

        // 1. Teacher start-now (idempotent)
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var start1 = await _client.PostAsync($"/api/live-sessions/groups/{cohortId}/start-now", null);
        start1.StatusCode.Should().Be(HttpStatusCode.OK);
        var join1 = await start1.Content.ReadFromJsonAsync<JoinLiveSessionResponseDto>();
        join1.Should().NotBeNull();
        join1!.IsOwner.Should().BeTrue();
        join1.SessionId.Should().NotBeNull();

        var start2 = await _client.PostAsync($"/api/live-sessions/groups/{cohortId}/start-now", null);
        start2.StatusCode.Should().Be(HttpStatusCode.OK);
        var join2 = await start2.Content.ReadFromJsonAsync<JoinLiveSessionResponseDto>();
        join2!.SessionId.Should().Be(join1.SessionId);

        // 2. Heartbeat
        var hbRes = await _client.PostAsync($"/api/live-sessions/{join1.SessionId}/heartbeat", null);
        hbRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 3. Student live-status & join & groups/my & groups/{id} (no email leak)
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);
        var statusRes = await _client.GetAsync($"/api/live-sessions/groups/{cohortId}/live-status");
        statusRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var liveStatus = await statusRes.Content.ReadFromJsonAsync<CohortLiveStatusDto>();
        liveStatus!.IsLive.Should().BeTrue();
        liveStatus.SessionId.Should().Be(join1.SessionId);

        var studentJoin = await _client.PostAsync($"/api/live-sessions/{join1.SessionId}/join", null);
        studentJoin.StatusCode.Should().Be(HttpStatusCode.OK);
        var studentJoinDto = await studentJoin.Content.ReadFromJsonAsync<JoinLiveSessionResponseDto>();
        studentJoinDto!.IsOwner.Should().BeFalse();

        var myGroupsRes = await _client.GetAsync("/api/groups/my");
        myGroupsRes.StatusCode.Should().Be(HttpStatusCode.OK);
        (await myGroupsRes.Content.ReadAsStringAsync()).Should().NotContain("@pragma.edu.az");

        var groupDetailRes = await _client.GetAsync($"/api/groups/{cohortId}");
        groupDetailRes.StatusCode.Should().Be(HttpStatusCode.OK);
        (await groupDetailRes.Content.ReadAsStringAsync()).Should().NotContain("@pragma.edu.az");

        // 4. Teacher ends session -> student cannot join
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var endRes = await _client.PostAsync($"/api/live-sessions/{join1.SessionId}/end", null);
        endRes.StatusCode.Should().Be(HttpStatusCode.OK);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);
        var joinAfterEnd = await _client.PostAsync($"/api/live-sessions/{join1.SessionId}/join", null);
        joinAfterEnd.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task LiveStatus_ClosesLiveSessionThatNeverSentHeartbeat()
    {
        var (cohortId, _) = await SeedCohortAndLiveSessionAsync();
        Guid staleId;
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            var stale = new LiveSession
            {
                CohortId = cohortId,
                Title = "Köhnə canlı dərs",
                ScheduledStartUtc = DateTime.UtcNow.AddDays(-5),
                StartedAtUtc = DateTime.UtcNow.AddDays(-5),
                DurationMinutes = 90,
                Status = LiveSessionStatus.Live,
                MeetingUrl = "https://meet.jit.si/stale-no-heartbeat"
            };
            context.LiveSessions.Add(stale);
            await context.SaveChangesAsync();
            staleId = stale.Id;
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            await LoginAsync("admin@pragma.edu.az", CustomWebApplicationFactory.TestAdminPassword));
        var res = await _client.GetAsync($"/api/live-sessions/groups/{cohortId}/live-status");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        (await res.Content.ReadAsStringAsync()).Should().Contain("\"isLive\":false");
        using var verify = _factory.Services.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<IAppDbContext>();
        (await db.LiveSessions.AsNoTracking().SingleAsync(s => s.Id == staleId)).Status.Should().Be(LiveSessionStatus.Ended);
    }
}
