using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.AiMentor;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Courses;
using Pragma.Application.DTOs.Enrollments;
using Pragma.Application.DTOs.Lessons;
using Pragma.Application.DTOs.LessonQa;
using Pragma.Application.DTOs.Notes;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Identity;
using Xunit;

namespace Pragma.IntegrationTests;

public class Stage7IntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;

    public Stage7IntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private async Task<(string Token, Guid UserId)> CreateAndLoginStudentAsync(string emailPrefix, bool isPro = false)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var email = $"{emailPrefix}_{Guid.NewGuid():N}@pragma.edu.az";
        var password = CustomWebApplicationFactory.TestDefaultPassword;
        var user = new ApplicationUser
        {
            Email = email,
            UserName = email,
            FirstName = "Integration",
            LastName = "Student",
            IsActive = true,
            IsPro = isPro,
            ProExpiresAtUtc = isPro ? DateTime.UtcNow.AddMonths(1) : null
        };

        var createResult = await userManager.CreateAsync(user, password);
        createResult.Succeeded.Should().BeTrue();
        await userManager.AddToRoleAsync(user, UserRoles.Student);

        var loginResponse = await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(email, password));
        loginResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var tokenResult = await loginResponse.Content.ReadFromJsonAsync<AuthResponseDto>();
        tokenResult.Should().NotBeNull();

        return (tokenResult!.AccessToken, user.Id);
    }

    private async Task<Guid> SeedProCourseAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<IAppDbContext>();

        var category = await context.Categories.FirstOrDefaultAsync();
        if (category == null)
        {
            category = new Category { Name = "Cloud AI", Slug = $"cloud-ai-{Guid.NewGuid():N}" };
            context.Categories.Add(category);
            await context.SaveChangesAsync();
        }

        var teacher = await context.Cohorts.Select(c => c.TeacherId).FirstOrDefaultAsync();

        var proCourse = new Course
        {
            Title = $"Integration Pro Masterclass {Guid.NewGuid():N}",
            Slug = $"pro-course-{Guid.NewGuid():N}",
            ShortDescription = "Exclusive pro course for integration testing",
            Status = CourseStatus.Published,
            DeliveryMode = DeliveryMode.SelfPaced,
            IsFree = false,
            IsPro = true,
            Price = 199m,
            CategoryId = category.Id,
            InstructorId = teacher != Guid.Empty ? teacher : Guid.NewGuid()
        };

        context.Courses.Add(proCourse);
        await context.SaveChangesAsync();
        return proCourse.Id;
    }

    private async Task<(Guid CourseId, Guid PreviewLessonId, Guid LockedLessonId)> SeedProCourseWithLessonsAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<IAppDbContext>();

        var category = await context.Categories.FirstOrDefaultAsync();
        if (category == null)
        {
            category = new Category { Name = "Cloud AI", Slug = $"cloud-ai-{Guid.NewGuid():N}" };
            context.Categories.Add(category);
            await context.SaveChangesAsync();
        }

        var teacher = await context.Cohorts.Select(c => c.TeacherId).FirstOrDefaultAsync();

        var proCourse = new Course
        {
            Title = $"Pro Gated Course {Guid.NewGuid():N}",
            Slug = $"pro-gated-{Guid.NewGuid():N}",
            ShortDescription = "Exclusive pro course with lessons",
            Status = CourseStatus.Published,
            DeliveryMode = DeliveryMode.SelfPaced,
            IsFree = false,
            IsPro = true,
            Price = 199m,
            CategoryId = category.Id,
            InstructorId = teacher != Guid.Empty ? teacher : Guid.NewGuid()
        };
        context.Courses.Add(proCourse);

        var module = new Module
        {
            CourseId = proCourse.Id,
            Title = "Module 1",
            OrderIndex = 1
        };
        context.Modules.Add(module);

        var previewLesson = new Lesson
        {
            ModuleId = module.Id,
            Title = "Preview Lesson",
            Content = "Preview lesson content",
            VideoUrl = "https://example.com/preview.mp4",
            OrderIndex = 1,
            Type = LessonType.Video,
            DurationSeconds = 600,
            IsPreview = true
        };
        var lockedLesson = new Lesson
        {
            ModuleId = module.Id,
            Title = "Locked Lesson",
            Content = "Secret pro lesson content",
            VideoUrl = "https://example.com/secret.mp4",
            OrderIndex = 2,
            Type = LessonType.Video,
            DurationSeconds = 1200,
            IsPreview = false
        };
        context.Lessons.AddRange(previewLesson, lockedLesson);
        await context.SaveChangesAsync();

        return (proCourse.Id, previewLesson.Id, lockedLesson.Id);
    }

    [Fact]
    public async Task GetCourses_FiltersByDeliveryModeAndIsPro()
    {
        // 1. Filter by DeliveryMode=Cohort
        var cohortResponse = await _client.GetAsync("/api/courses?DeliveryMode=Cohort");
        cohortResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var cohortResult = await cohortResponse.Content.ReadFromJsonAsync<PagedResult<CourseSummaryDto>>();
        cohortResult.Should().NotBeNull();
        cohortResult!.Items.Should().OnlyContain(c => c.DeliveryMode == DeliveryMode.Cohort);

        // 2. Filter by IsPro=true
        await SeedProCourseAsync();
        var proResponse = await _client.GetAsync("/api/courses?IsPro=true");
        proResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var proResult = await proResponse.Content.ReadFromJsonAsync<PagedResult<CourseSummaryDto>>();
        proResult.Should().NotBeNull();
        proResult!.Items.Should().OnlyContain(c => c.IsPro == true);
    }

    [Fact]
    public async Task SubscriptionEndpoints_UpgradeAndCancelWorkflow()
    {
        var (token, _) = await CreateAndLoginStudentAsync("sub_user", isPro: false);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // 1. Initial status -> Free
        var statusResponse = await _client.GetAsync("/api/subscription/status");
        statusResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var status = await statusResponse.Content.ReadFromJsonAsync<SubscriptionStatusDto>();
        status.Should().NotBeNull();
        status!.IsPro.Should().BeFalse();
        status.PlanName.Should().Be("Free");

        // 2. Pay for the monthly plan -> 30 days of Pro
        var paid = await ProCheckoutTestHelper.PurchaseProAsync(_client);
        var upgradedStatus = paid.Subscription;
        upgradedStatus.Should().NotBeNull();
        upgradedStatus!.IsPro.Should().BeTrue();
        upgradedStatus.PlanName.Should().Be("Pragma LMS Pro");
        upgradedStatus.DaysRemaining.Should().BeInRange(29, 31);

        // 3. Cancel Pro -> stays active until paid period ends, AutoRenew becomes false
        var cancelResponse = await _client.PostAsync("/api/subscription/cancel", null);
        cancelResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var cancelledStatus = await cancelResponse.Content.ReadFromJsonAsync<SubscriptionStatusDto>();
        cancelledStatus.Should().NotBeNull();
        cancelledStatus!.IsPro.Should().BeTrue();
        cancelledStatus.AutoRenew.Should().BeFalse();
        cancelledStatus.PlanName.Should().Be("Pragma LMS Pro");
        cancelledStatus.ExpiresAtUtc.Should().NotBeNull();

        // 4. Cancelling again returns Conflict (already cancelled)
        var duplicateCancel = await _client.PostAsync("/api/subscription/cancel", null);
        duplicateCancel.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task EnrollCourse_ProCourseGatingAndUpgradeAccess()
    {
        var proCourseId = await SeedProCourseAsync();

        // 1. Free student tries to enroll -> Forbidden 403 (Pro required)
        var (freeToken, _) = await CreateAndLoginStudentAsync("free_student", isPro: false);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", freeToken);

        var enrollForbiddenResponse = await _client.PostAsync($"/api/courses/{proCourseId}/enroll", null);
        enrollForbiddenResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 2. Student pays for Pro -> Enrolling now succeeds
        await ProCheckoutTestHelper.PurchaseProAsync(_client);

        var enrollSuccessResponse = await _client.PostAsync($"/api/courses/{proCourseId}/enroll", null);
        enrollSuccessResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var enrollment = await enrollSuccessResponse.Content.ReadFromJsonAsync<EnrollmentDto>();
        enrollment.Should().NotBeNull();
        enrollment!.CourseId.Should().Be(proCourseId);
    }

    [Fact]
    public async Task AiAsk_GlobalQuestion_Authenticated_ReturnsGroundedAcademicAnswer()
    {
        var (token, _) = await CreateAndLoginStudentAsync("ai_student", isPro: false);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.PostAsJsonAsync("/api/ai/ask", new AiAskRequestDto("Yekun bal necə hesablanır?"));
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var result = await response.Content.ReadFromJsonAsync<AiAskResponseDto>();
        result.Should().NotBeNull();
        result!.Answer.Should().Contain("Pragma LMS Yekun Bal");
        result.Answer.Should().Contain("30%");
        result.Answer.Should().Contain("40%");
        result.SuggestedFollowUps.Should().NotBeEmpty();
    }

    [Fact]
    public async Task AiAsk_AnonymousUser_Returns401Unauthorized()
    {
        _client.DefaultRequestHeaders.Authorization = null;

        var response = await _client.PostAsJsonAsync("/api/ai/ask", new AiAskRequestDto("Platforma qaydaları necədir?"));
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetCourses_InvalidEnumQuery_Returns400BadRequest()
    {
        var response = await _client.GetAsync("/api/courses?Level=InvalidLevelValue");
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task CourseDetail_AnonymousUser_ReturnsOnlySyllabusSummariesWithoutContent_AndLockedLessonDenied()
    {
        var (courseId, previewLessonId, lockedLessonId) = await SeedProCourseWithLessonsAsync();
        _client.DefaultRequestHeaders.Authorization = null;

        // 1. Course details endpoint returns course with modules and LessonSummaryDto
        var courseResponse = await _client.GetAsync($"/api/courses/{courseId}");
        courseResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var courseDetail = await courseResponse.Content.ReadFromJsonAsync<CourseDetailDto>();
        courseDetail.Should().NotBeNull();
        courseDetail!.Modules.Should().NotBeEmpty();

        var lessons = courseDetail.Modules.SelectMany(m => m.Lessons).ToList();
        lessons.Should().HaveCount(2);
        lessons.Should().Contain(l => l.Id == previewLessonId && l.IsPreview);
        lessons.Should().Contain(l => l.Id == lockedLessonId && !l.IsPreview);

        // 2. Anonymous access to locked lesson returns 401 Unauthorized (unauthenticated)
        var lockedLessonResponse = await _client.GetAsync($"/api/lessons/{lockedLessonId}");
        lockedLessonResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 3. Authenticated non-enrolled student gets 403 Forbidden
        var (freeToken, _) = await CreateAndLoginStudentAsync("non_enrolled_tester", isPro: false);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", freeToken);
        var authLockedResponse = await _client.GetAsync($"/api/lessons/{lockedLessonId}");
        authLockedResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        _client.DefaultRequestHeaders.Authorization = null;

        // 4. Anonymous access to preview lesson succeeds with content
        var previewLessonResponse = await _client.GetAsync($"/api/lessons/{previewLessonId}");
        previewLessonResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var previewDetail = await previewLessonResponse.Content.ReadFromJsonAsync<LessonDetailDto>();
        previewDetail.Should().NotBeNull();
        previewDetail!.Content.Should().Be("Preview lesson content");
        previewDetail.VideoUrl.Should().Be("https://example.com/preview.mp4");
    }

    [Fact]
    public async Task ProCourse_FreeStudent_CannotWriteProgressNotesOrQa_Returns403()
    {
        var (_, _, lockedLessonId) = await SeedProCourseWithLessonsAsync();
        var (freeToken, _) = await CreateAndLoginStudentAsync("free_gate_test", isPro: false);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", freeToken);

        // 1. Progress toggle on locked lesson returns 403 Forbidden
        var progressResponse = await _client.PostAsync($"/api/lessons/{lockedLessonId}/toggle-complete", null);
        progressResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 2. Note creation on locked lesson returns 403 Forbidden
        var noteDto = new CreateLessonNoteRequestDto(15, "Private note attempt");
        var noteResponse = await _client.PostAsJsonAsync($"/api/lessons/{lockedLessonId}/notes", noteDto);
        noteResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 3. Q&A question creation on locked lesson returns 403 Forbidden
        var questionDto = new CreateLessonQuestionDto("Lesson query", "Can I ask without enrolling?");
        var qaResponse = await _client.PostAsJsonAsync($"/api/v1/lessons/{lockedLessonId}/questions", questionDto);
        qaResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ProCourse_ExpiredProStudent_CannotAccessLockedLessonContent_ButCanAccessPreviewLesson()
    {
        var (_, previewLessonId, lockedLessonId) = await SeedProCourseWithLessonsAsync();

        // Create student whose Pro expired 2 days ago
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var email = $"expired_pro_{Guid.NewGuid():N}@pragma.edu.az";
        var password = CustomWebApplicationFactory.TestDefaultPassword;
        var user = new ApplicationUser
        {
            Email = email,
            UserName = email,
            FirstName = "Expired",
            LastName = "ProStudent",
            IsActive = true,
            IsPro = false,
            ProExpiresAtUtc = DateTime.UtcNow.AddDays(-2)
        };
        var createResult = await userManager.CreateAsync(user, password);
        createResult.Succeeded.Should().BeTrue();
        await userManager.AddToRoleAsync(user, UserRoles.Student);

        var loginResponse = await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(email, password));
        loginResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var tokenResult = await loginResponse.Content.ReadFromJsonAsync<AuthResponseDto>();
        tokenResult.Should().NotBeNull();

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenResult!.AccessToken);

        // 1. Expired Pro student cannot access locked lesson content -> 403 Forbidden
        var lockedResponse = await _client.GetAsync($"/api/lessons/{lockedLessonId}");
        lockedResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 2. Expired Pro student can access preview lesson content -> 200 OK
        var previewResponse = await _client.GetAsync($"/api/lessons/{previewLessonId}");
        previewResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var previewDetail = await previewResponse.Content.ReadFromJsonAsync<LessonDetailDto>();
        previewDetail.Should().NotBeNull();
        previewDetail!.Content.Should().Be("Preview lesson content");
    }

    [Fact]
    public async Task AiAndQuizEndpoints_EnforceProEnrollPreviewAndNoAnswerLeakage()
    {
        var (proCourseId, previewLessonId, lockedLessonId) = await SeedProCourseWithLessonsAsync();

        Guid quizId;
        Guid questionId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Pragma.Infrastructure.Persistence.AppDbContext>();
            var quiz = new Pragma.Domain.Entities.Quiz
            {
                LessonId = lockedLessonId,
                Title = "Pro Quiz",
                PassingScorePercentage = 70,
                TimeLimitMinutes = 10,
                MaxAttempts = 3
            };
            var q = new Pragma.Domain.Entities.Question
            {
                Text = "What is DI?",
                Points = 10,
                OrderIndex = 1
            };
            q.Options.Add(new Pragma.Domain.Entities.AnswerOption { Text = "Dependency Injection", IsCorrect = true });
            q.Options.Add(new Pragma.Domain.Entities.AnswerOption { Text = "Direct Index", IsCorrect = false });
            quiz.Questions.Add(q);
            db.Quizzes.Add(quiz);
            await db.SaveChangesAsync();
            quizId = quiz.Id;
            questionId = q.Id;
        }

        // 1. Anonymous -> 401
        _client.DefaultRequestHeaders.Authorization = null;
        var anonAi = await _client.PostAsJsonAsync($"/api/lessons/{lockedLessonId}/ai-ask", new { question = "Explain" });
        anonAi.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var anonHint = await _client.GetAsync($"/api/quizzes/{quizId}/questions/{questionId}/hint");
        anonHint.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var anonQuiz = await _client.GetAsync($"/api/lessons/{lockedLessonId}/quiz");
        anonQuiz.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // Helper to create student and login
        async Task<string> CreateStudentAndLoginAsync(bool isPro, DateTime? expiresUtc, bool enroll)
        {
            using var scope = _factory.Services.CreateScope();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var db = scope.ServiceProvider.GetRequiredService<Pragma.Infrastructure.Persistence.AppDbContext>();
            var email = $"ai_test_{Guid.NewGuid():N}@pragma.edu.az";
            var pw = CustomWebApplicationFactory.TestDefaultPassword;
            var user = new ApplicationUser
            {
                Email = email,
                UserName = email,
                FirstName = "Test",
                LastName = "Student",
                IsActive = true,
                IsPro = isPro,
                ProExpiresAtUtc = expiresUtc
            };
            (await userManager.CreateAsync(user, pw)).Succeeded.Should().BeTrue();
            await userManager.AddToRoleAsync(user, UserRoles.Student);

            if (enroll)
            {
                db.Enrollments.Add(new Pragma.Domain.Entities.Enrollment { CourseId = proCourseId, StudentId = user.Id });
                await db.SaveChangesAsync();
            }

            var loginRes = await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(email, pw));
            loginRes.EnsureSuccessStatusCode();
            var tok = await loginRes.Content.ReadFromJsonAsync<AuthResponseDto>();
            return tok!.AccessToken;
        }

        // 2. Not enrolled (even if Pro) -> 403 on locked lesson AI, hint, quiz; 200 on preview lesson AI
        var notEnrolledToken = await CreateStudentAndLoginAsync(isPro: true, expiresUtc: DateTime.UtcNow.AddMonths(1), enroll: false);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", notEnrolledToken);
        (await _client.PostAsJsonAsync($"/api/lessons/{lockedLessonId}/ai-ask", new { question = "Explain" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await _client.GetAsync($"/api/quizzes/{quizId}/questions/{questionId}/hint")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await _client.GetAsync($"/api/lessons/{lockedLessonId}/quiz")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await _client.PostAsJsonAsync($"/api/lessons/{previewLessonId}/ai-ask", new { question = "Explain preview" })).StatusCode.Should().Be(HttpStatusCode.OK);

        // 3. Free student in Pro course -> 403 on locked lesson AI, hint, quiz; 200 on preview lesson AI
        var freeToken = await CreateStudentAndLoginAsync(isPro: false, expiresUtc: null, enroll: false);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", freeToken);
        (await _client.PostAsJsonAsync($"/api/lessons/{lockedLessonId}/ai-ask", new { question = "Explain" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await _client.GetAsync($"/api/quizzes/{quizId}/questions/{questionId}/hint")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await _client.GetAsync($"/api/lessons/{lockedLessonId}/quiz")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await _client.PostAsJsonAsync($"/api/lessons/{previewLessonId}/ai-ask", new { question = "Explain preview" })).StatusCode.Should().Be(HttpStatusCode.OK);

        // 4. Expired Pro (enrolled) -> 403 on locked lesson AI, hint, quiz
        var expiredToken = await CreateStudentAndLoginAsync(isPro: true, expiresUtc: DateTime.UtcNow.AddDays(-1), enroll: true);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", expiredToken);
        (await _client.PostAsJsonAsync($"/api/lessons/{lockedLessonId}/ai-ask", new { question = "Explain" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await _client.GetAsync($"/api/quizzes/{quizId}/questions/{questionId}/hint")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await _client.GetAsync($"/api/lessons/{lockedLessonId}/quiz")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 5. Active Pro (enrolled) -> 200 on locked lesson AI, hint (no correct/answer field), quiz
        var activeProToken = await CreateStudentAndLoginAsync(isPro: true, expiresUtc: DateTime.UtcNow.AddMonths(1), enroll: true);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", activeProToken);
        (await _client.PostAsJsonAsync($"/api/lessons/{lockedLessonId}/ai-ask", new { question = "Explain" })).StatusCode.Should().Be(HttpStatusCode.OK);

        var hintRes = await _client.GetAsync($"/api/quizzes/{quizId}/questions/{questionId}/hint");
        hintRes.StatusCode.Should().Be(HttpStatusCode.Forbidden, "Sokratik ipucu tələbəyə həmişə bağlıdır");
        var hintJson = await hintRes.Content.ReadAsStringAsync();
        hintJson.Should().Contain("Ai.BlockedDuringQuiz");
        hintJson.ToLowerInvariant().Should().NotContain("iscorrect");
        hintJson.ToLowerInvariant().Should().NotContain("dependency injection");

        (await _client.GetAsync($"/api/lessons/{lockedLessonId}/quiz")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task EnrollmentLimits_FreeStudentLimitedToTwoActiveCourses_ProUnlimited_AndCohortAutoJoinsGroup()
    {
        Guid c1, c2, c3Cohort, cohortId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Pragma.Infrastructure.Persistence.AppDbContext>();
            var cat = new Category { Name = "LimitsCat", Slug = $"limits-cat-{Guid.NewGuid():N}" };
            db.Categories.Add(cat);
            var instructorId = Guid.NewGuid();

            var course1 = new Course { Title = "Self 1", Slug = $"self-1-{Guid.NewGuid():N}", Status = CourseStatus.Published, IsFree = true, DeliveryMode = DeliveryMode.SelfPaced, Category = cat, InstructorId = instructorId };
            var course2 = new Course { Title = "Self 2", Slug = $"self-2-{Guid.NewGuid():N}", Status = CourseStatus.Published, IsFree = true, DeliveryMode = DeliveryMode.SelfPaced, Category = cat, InstructorId = instructorId };
            var course3 = new Course { Title = "Cohort 3", Slug = $"cohort-3-{Guid.NewGuid():N}", Status = CourseStatus.Published, IsFree = true, DeliveryMode = DeliveryMode.Cohort, Category = cat, InstructorId = instructorId };
            var cohort = new Cohort { Name = "Auto Cohort A", Course = course3, TeacherId = instructorId, StartDate = DateTime.UtcNow, Status = CohortStatus.Active };
            db.AddRange(course1, course2, course3, cohort);
            await db.SaveChangesAsync();
            c1 = course1.Id;
            c2 = course2.Id;
            c3Cohort = course3.Id;
            cohortId = cohort.Id;
        }

        var (token, _) = await CreateAndLoginStudentAsync("limit_student", isPro: false);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        (await _client.PostAsync($"/api/courses/{c1}/enroll", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await _client.PostAsync($"/api/courses/{c2}/enroll", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        var limitsFree = await _client.GetFromJsonAsync<EnrollmentLimitsDto>("/api/enrollments/limits");
        limitsFree!.IsPro.Should().BeFalse();
        limitsFree.ActiveCourseCount.Should().Be(2);
        limitsFree.MaxActiveCourses.Should().Be(2);
        limitsFree.RemainingActiveSlots.Should().Be(0);

        var blockedRes = await _client.PostAsync($"/api/courses/{c3Cohort}/enroll", null);
        blockedRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var problemText = await blockedRes.Content.ReadAsStringAsync();
        problemText.Should().Contain("Enrollment.ActiveLimitReached");

        // Upgrade to Pro -> unlimited courses + Cohort course auto-joins Qruplarım
        await ProCheckoutTestHelper.PurchaseProAsync(_client);
        var limitsPro = await _client.GetFromJsonAsync<EnrollmentLimitsDto>("/api/enrollments/limits");
        limitsPro!.IsPro.Should().BeTrue();
        limitsPro.MaxActiveCourses.Should().BeNull();

        (await _client.PostAsync($"/api/courses/{c3Cohort}/enroll", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var groups = await _client.GetFromJsonAsync<List<Pragma.Application.DTOs.Groups.GroupCardDto>>("/api/groups/my");
        groups!.Should().Contain(g => g.CohortId == cohortId);
    }

    [Fact]
    public async Task AiQuota_FreeStudentLimitedDaily_ProStudentUnlimited()
    {
        var (token, _) = await CreateAndLoginStudentAsync("ai_quota_student", isPro: false);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var initialQuota = await _client.GetFromJsonAsync<AiQuotaDto>("/api/ai/quota");
        initialQuota!.IsUnlimited.Should().BeFalse();
        initialQuota.DailyLimit.Should().Be(10);
        initialQuota.RemainingToday.Should().Be(10);

        for (int i = 0; i < 10; i++)
        {
            var okRes = await _client.PostAsJsonAsync("/api/ai/ask", new AiAskRequestDto($"Yekun bal necə hesablanır? #{i}"));
            okRes.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        var exceededRes = await _client.PostAsJsonAsync("/api/ai/ask", new AiAskRequestDto("QB limiti nədir?"));
        exceededRes.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        (await exceededRes.Content.ReadAsStringAsync()).Should().Contain("Ai.DailyQuotaExceeded");

        // Upgrade to Pro -> unlimited daily AI quota
        await ProCheckoutTestHelper.PurchaseProAsync(_client);
        var proQuota = await _client.GetFromJsonAsync<AiQuotaDto>("/api/ai/quota");
        proQuota!.IsUnlimited.Should().BeTrue();
        proQuota.DailyLimit.Should().BeNull();

        var afterProRes = await _client.PostAsJsonAsync("/api/ai/ask", new AiAskRequestDto("QB limiti nədir?"));
        afterProRes.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
