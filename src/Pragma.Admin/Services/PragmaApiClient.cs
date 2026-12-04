using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Admin;
using Pragma.Application.DTOs.Announcements;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Categories;
using Pragma.Application.DTOs.Certificates;
using Pragma.Application.DTOs.Cohorts;
using Pragma.Application.DTOs.Courses;
using Pragma.Application.DTOs.Gamification;
using Pragma.Application.DTOs.Gradebook;
using Pragma.Application.DTOs.Lessons;
using Pragma.Application.DTOs.Modules;
using Pragma.Domain.Enums;

namespace Pragma.Admin.Services;

public class PragmaApiClient : IPragmaApiClient
{
    private readonly HttpClient _httpClient;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public PragmaApiClient(HttpClient httpClient, IHttpContextAccessor httpContextAccessor)
    {
        _httpClient = httpClient;
        _httpContextAccessor = httpContextAccessor;
    }

    private void AttachBearerToken()
    {
        var token = _httpContextAccessor.HttpContext?.User?.FindFirst("AccessToken")?.Value;
        if (!string.IsNullOrEmpty(token))
        {
            _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
    }

    // ==========================================
    // 1. AUTH & DASHBOARD
    // ==========================================

    public async Task<AuthResponseDto?> LoginAsync(string email, string password, CancellationToken ct = default) =>
        (await LoginDetailedAsync(email, password, ct)).Auth;

    public async Task<ApiLoginOutcome> LoginDetailedAsync(string email, string password, CancellationToken ct = default)
    {
        var payload = JsonSerializer.Serialize(new { email, password });
        using var content = new StringContent(payload, Encoding.UTF8, "application/json");

        try
        {
            using var response = await _httpClient.PostAsync("auth/login", content, ct);
            var json = await response.Content.ReadAsStringAsync(ct);
            if (response.IsSuccessStatusCode)
                return new ApiLoginOutcome(
                    JsonSerializer.Deserialize<AuthResponseDto>(json, JsonOptions),
                    (int)response.StatusCode,
                    RefreshToken: RefreshTokenCookie.Read(response));

            return ParseLoginProblem((int)response.StatusCode, json);
        }
        catch (Exception ex) when (ApiUnavailability.IsUnreachable(ex, ct))
        {
            return ApiLoginOutcome.Unreachable();
        }
    }

    private static ApiLoginOutcome ParseLoginProblem(int statusCode, string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            return new ApiLoginOutcome(
                null,
                statusCode,
                root.TryGetProperty("title", out var title) ? title.GetString() : null,
                root.TryGetProperty("detail", out var detail) ? detail.GetString() : null,
                TryGetInt(root, "retryAfterSeconds"),
                TryGetInt(root, "remainingAttempts"));
        }
        catch (JsonException)
        {
            return new ApiLoginOutcome(null, statusCode);
        }
    }

    private static int? TryGetInt(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : null;

    public async Task<SystemStatisticsDto?> GetSystemStatisticsAsync(CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.GetAsync("admin/statistics", ct);
        if (!response.IsSuccessStatusCode)
            return null;

        var json = await response.Content.ReadAsStringAsync(ct);
        return JsonSerializer.Deserialize<SystemStatisticsDto>(json, JsonOptions);
    }

    public async Task<(byte[] Bytes, string FileName)?> DownloadSystemReportExcelAsync(CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.GetAsync("admin/statistics/export-excel", ct);
        if (!response.IsSuccessStatusCode)
            return null;

        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        var fileName = response.Content.Headers.ContentDisposition?.FileNameStar 
            ?? response.Content.Headers.ContentDisposition?.FileName 
            ?? $"Pragma_SystemReport_{DateTime.UtcNow:yyyyMMdd_HHmm}.xlsx";

        return (bytes, fileName.Trim('"'));
    }

    // ==========================================
    // 2. COURSES & CATEGORIES
    // ==========================================

    public async Task<PagedResult<CourseSummaryDto>?> GetCoursesAsync(string? search = null, int pageNumber = 1, int pageSize = 50, CancellationToken ct = default)
    {
        AttachBearerToken();
        var url = $"courses?pageNumber={pageNumber}&pageSize={pageSize}&includeAllStatuses=true";
        if (!string.IsNullOrWhiteSpace(search))
            url += $"&search={Uri.EscapeDataString(search)}";

        var response = await _httpClient.GetAsync(url, ct);
        if (!response.IsSuccessStatusCode)
            return null;

        var json = await response.Content.ReadAsStringAsync(ct);
        return JsonSerializer.Deserialize<PagedResult<CourseSummaryDto>>(json, JsonOptions);
    }

    public async Task<CourseDetailDto?> GetCourseByIdAsync(Guid id, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.GetAsync($"courses/{id}", ct);
        if (!response.IsSuccessStatusCode)
            return null;

        var json = await response.Content.ReadAsStringAsync(ct);
        return JsonSerializer.Deserialize<CourseDetailDto>(json, JsonOptions);
    }

    public async Task<Guid?> CreateCourseAsync(CreateCourseDto dto, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(dto);
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PostAsync("courses", content, ct);
        if (!response.IsSuccessStatusCode) return null;
        var resultJson = await response.Content.ReadAsStringAsync(ct);
        if (Guid.TryParse(resultJson.Trim('"'), out var id)) return id;
        return null;
    }

    public async Task<(bool Success, string? ErrorMessage)> UpdateCourseAsync(Guid id, UpdateCourseDto dto, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(dto);
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PutAsync($"courses/{id}", content, ct);
        if (response.IsSuccessStatusCode)
            return (true, null);

        var err = await ExtractErrorMessageAsync(response, "Kurs yenilənərkən xəta baş verdi.", ct);
        return (false, err);
    }

    public async Task<(bool Success, string? ErrorMessage)> PublishCourseAsync(Guid id, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.PutAsync($"courses/{id}/publish", null, ct);
        if (response.IsSuccessStatusCode)
            return (true, null);

        var err = await ExtractErrorMessageAsync(response, "Kurs dərc edilərkən xəta baş verdi.", ct);
        return (false, err);
    }

    public async Task<(bool Success, string? ErrorMessage)> UnpublishCourseAsync(Guid id, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.PutAsync($"courses/{id}/unpublish", null, ct);
        if (response.IsSuccessStatusCode)
            return (true, null);

        var err = await ExtractErrorMessageAsync(response, "Kurs qaralamaya qaytarılarkən xəta baş verdi.", ct);
        return (false, err);
    }

    public async Task<(bool Success, string? ErrorMessage)> DeleteCourseAsync(Guid id, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.DeleteAsync($"courses/{id}", ct);
        return await ToOutcomeAsync(response, "Kurs silinərkən xəta baş verdi.", ct);
    }

    public async Task<Guid?> CreateModuleAsync(Guid courseId, CreateModuleDto dto, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(dto);
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PostAsync($"courses/{courseId}/modules", content, ct);
        if (!response.IsSuccessStatusCode) return null;
        var resultJson = await response.Content.ReadAsStringAsync(ct);
        if (Guid.TryParse(resultJson.Trim('"'), out var id)) return id;
        return null;
    }

    public async Task<(bool Success, string? ErrorMessage)> UpdateModuleAsync(Guid courseId, Guid moduleId, UpdateModuleDto dto, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(dto);
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PutAsync($"courses/{courseId}/modules/{moduleId}", content, ct);
        return await ToOutcomeAsync(response, "Fəsil yenilənərkən xəta baş verdi.", ct);
    }

    public async Task<(bool Success, string? ErrorMessage)> DeleteModuleAsync(Guid courseId, Guid moduleId, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.DeleteAsync($"courses/{courseId}/modules/{moduleId}", ct);
        return await ToOutcomeAsync(response, "Fəsil silinərkən xəta baş verdi.", ct);
    }

    public async Task<Guid?> CreateLessonAsync(Guid courseId, Guid moduleId, CreateLessonDto dto, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(dto);
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PostAsync($"courses/{courseId}/modules/{moduleId}/lessons", content, ct);
        if (!response.IsSuccessStatusCode) return null;
        var resultJson = await response.Content.ReadAsStringAsync(ct);
        if (Guid.TryParse(resultJson.Trim('"'), out var id)) return id;
        return null;
    }

    public async Task<(bool Success, string? ErrorMessage)> UpdateLessonAsync(Guid courseId, Guid moduleId, Guid lessonId, UpdateLessonDto dto, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(dto);
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PutAsync($"courses/{courseId}/modules/{moduleId}/lessons/{lessonId}", content, ct);
        return await ToOutcomeAsync(response, "Dərs yenilənərkən xəta baş verdi.", ct);
    }

    public async Task<(bool Success, string? ErrorMessage)> DeleteLessonAsync(Guid courseId, Guid moduleId, Guid lessonId, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.DeleteAsync($"courses/{courseId}/modules/{moduleId}/lessons/{lessonId}", ct);
        return await ToOutcomeAsync(response, "Dərs silinərkən xəta baş verdi.", ct);
    }

    public async Task<IReadOnlyList<CategoryDto>?> GetCategoriesAsync(CancellationToken ct = default)
    {
        var response = await _httpClient.GetAsync("categories", ct);
        if (!response.IsSuccessStatusCode)
            return null;

        var json = await response.Content.ReadAsStringAsync(ct);
        return JsonSerializer.Deserialize<IReadOnlyList<CategoryDto>>(json, JsonOptions);
    }

    public async Task<(bool Success, string? ErrorMessage)> CreateCategoryAsync(CreateCategoryDto dto, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(dto);
        var content = new StringContent(payload, Encoding.UTF8, "application/json");

        var response = await _httpClient.PostAsync("categories", content, ct);
        if (response.IsSuccessStatusCode)
            return (true, null);

        var err = await ExtractErrorMessageAsync(response, "Kateqoriya yaradılarkən xəta baş verdi.", ct);
        return (false, err);
    }

    public async Task<(bool Success, string? ErrorMessage)> UpdateCategoryAsync(Guid id, CreateCategoryDto dto, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(dto);
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PutAsync($"categories/{id}", content, ct);
        if (response.IsSuccessStatusCode)
            return (true, null);

        var err = await ExtractErrorMessageAsync(response, "Kateqoriya yenilənərkən xəta baş verdi.", ct);
        return (false, err);
    }

    public async Task<(bool Success, string? ErrorMessage)> DeleteCategoryAsync(Guid id, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.DeleteAsync($"categories/{id}", ct);
        if (response.IsSuccessStatusCode)
            return (true, null);

        var err = await ExtractErrorMessageAsync(response, "Kateqoriya silinə bilmədi.", ct);
        return (false, err);
    }

    // ==========================================
    // 3. COHORTS (GROUPS, ATTENDANCE & GRADES)
    // ==========================================

    public async Task<PagedResult<CohortSummaryDto>?> GetCohortsAsync(Guid? courseId = null, Guid? teacherId = null, CohortStatus? status = null, int pageNumber = 1, int pageSize = 50, CancellationToken ct = default)
    {
        AttachBearerToken();
        var url = $"cohorts?pageNumber={pageNumber}&pageSize={pageSize}";
        if (courseId.HasValue) url += $"&courseId={courseId.Value}";
        if (teacherId.HasValue) url += $"&teacherId={teacherId.Value}";
        if (status.HasValue) url += $"&status={status.Value}";

        var response = await _httpClient.GetAsync(url, ct);
        if (!response.IsSuccessStatusCode)
            return null;

        var json = await response.Content.ReadAsStringAsync(ct);
        return JsonSerializer.Deserialize<PagedResult<CohortSummaryDto>>(json, JsonOptions);
    }

    public async Task<CohortDetailDto?> GetCohortByIdAsync(Guid id, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.GetAsync($"cohorts/{id}", ct);
        if (!response.IsSuccessStatusCode)
            return null;

        var json = await response.Content.ReadAsStringAsync(ct);
        return JsonSerializer.Deserialize<CohortDetailDto>(json, JsonOptions);
    }

    public async Task<(Guid? Id, string? ErrorMessage)> CreateCohortAsync(CreateCohortDto dto, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(dto);
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PostAsync("cohorts", content, ct);
        if (!response.IsSuccessStatusCode)
            return (null, await ExtractProblemMessageAsync(response, "Kohort yaradılarkən xəta baş verdi.", ct));

        var resultJson = await response.Content.ReadAsStringAsync(ct);
        return Guid.TryParse(resultJson.Trim('"'), out var id)
            ? (id, null)
            : (null, "Kohort yaradıldı, lakin API cavabında ID tapılmadı.");
    }

    public async Task<(bool Success, string? ErrorMessage)> UpdateCohortAsync(Guid id, UpdateCohortDto dto, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(dto);
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PutAsync($"cohorts/{id}", content, ct);
        return await ToOutcomeAsync(response, "Kohort yenilənərkən xəta baş verdi.", ct);
    }

    public async Task<(bool Success, string? ErrorMessage)> DeleteCohortAsync(Guid id, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.DeleteAsync($"cohorts/{id}", ct);
        return await ToOutcomeAsync(response, "Kohort silinərkən xəta baş verdi.", ct);
    }

    public async Task<(bool Success, string? ErrorMessage)> EnrollStudentInCohortAsync(Guid cohortId, Guid studentId, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(new { studentId });
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PostAsync($"cohorts/{cohortId}/students", content, ct);
        return await ToOutcomeAsync(response, "Tələbəni kohorta qeydiyyatdan keçirmək mümkün olmadı.", ct);
    }

    public async Task<(bool Success, string? ErrorMessage)> ReinstateStudentInCohortAsync(Guid cohortId, Guid studentId, string reason, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(new { reason });
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PostAsync($"cohorts/{cohortId}/students/{studentId}/reinstate", content, ct);
        return await ToOutcomeAsync(response, "Tələbəni bərpa etmək mümkün olmadı.", ct);
    }

    public async Task<(IReadOnlyCollection<CohortStudentEligibilityDto>? Students, string? ErrorMessage)> GetCohortEligibilityAsync(Guid cohortId, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.GetAsync($"certificates/cohorts/{cohortId}/eligibility", ct);
        if (!response.IsSuccessStatusCode)
            return (null, await ExtractProblemMessageAsync(response, "Sertifikat uyğunluğu yoxlanıla bilmədi.", ct));

        var json = await response.Content.ReadAsStringAsync(ct);
        return (JsonSerializer.Deserialize<List<CohortStudentEligibilityDto>>(json, JsonOptions) ?? [], null);
    }

    public async Task<(int? Issued, string? ErrorMessage)> IssueCohortCertificatesAsync(Guid cohortId, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.PostAsync($"certificates/cohorts/{cohortId}/issue", null, ct);
        if (!response.IsSuccessStatusCode)
            return (null, await ExtractProblemMessageAsync(response, "Sertifikatlar verilə bilmədi.", ct));

        var json = await response.Content.ReadAsStringAsync(ct);
        return (JsonSerializer.Deserialize<int>(json, JsonOptions), null);
    }

    public async Task<(bool Success, string? ErrorMessage)> FinalizeCohortAsync(Guid cohortId, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.PostAsync($"cohorts/{cohortId}/finalize", null, ct);
        return await ToOutcomeAsync(response, "Kohort bitirilə bilmədi.", ct);
    }

    public async Task<(bool Success, string? ErrorMessage)> AdjustAttendanceAsync(Guid cohortId, Guid studentId, DateOnly date, AttendanceStatus status, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(new
        {
            date = date.ToString("yyyy-MM-dd"),
            entries = new[] { new { studentId, status } }
        });
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PostAsync($"cohorts/{cohortId}/attendance", content, ct);
        return await ToOutcomeAsync(response, "Davamiyyət düzəlişi icra edilə bilmədi.", ct);
    }

    public async Task<IReadOnlyCollection<CohortStudentDto>?> GetCohortStudentsAsync(Guid cohortId, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.GetAsync($"cohorts/{cohortId}/students", ct);
        if (!response.IsSuccessStatusCode)
            return null;

        var json = await response.Content.ReadAsStringAsync(ct);
        return JsonSerializer.Deserialize<IReadOnlyCollection<CohortStudentDto>>(json, JsonOptions);
    }

    public async Task<(bool Success, string? ErrorMessage)> AdjustGradeAsync(AdjustGradeDto dto, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(dto);
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PostAsync("admin/grades/adjust", content, ct);
        return await ToOutcomeAsync(response, "Bal düzəlişi icra edilə bilmədi.", ct);
    }

    // ==========================================
    // 4. CERTIFICATES REGISTRY & REVOCATION
    // ==========================================

    public async Task<PagedResult<CertificateAdminListItemDto>?> GetCertificatesAsync(string? search = null, bool? isRevoked = null, int pageNumber = 1, int pageSize = 20, CancellationToken ct = default)
    {
        AttachBearerToken();
        var url = $"certificates?pageNumber={pageNumber}&pageSize={pageSize}";
        if (!string.IsNullOrWhiteSpace(search)) url += $"&search={Uri.EscapeDataString(search)}";
        if (isRevoked.HasValue) url += $"&isRevoked={isRevoked.Value}";

        var response = await _httpClient.GetAsync(url, ct);
        if (!response.IsSuccessStatusCode)
            return null;

        var json = await response.Content.ReadAsStringAsync(ct);
        return JsonSerializer.Deserialize<PagedResult<CertificateAdminListItemDto>>(json, JsonOptions);
    }

    public async Task<(bool Success, string? ErrorMessage)> RevokeCertificateAsync(string code, string reason, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(new { reason });
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PostAsync($"certificates/{Uri.EscapeDataString(code)}/revoke", content, ct);
        return await ToOutcomeAsync(response, "Sertifikat ləğv edilərkən xəta baş verdi.", ct);
    }

    // ==========================================
    // 5. USERS & ROLES
    // ==========================================

    public async Task<PagedResult<AdminUserListItemDto>?> GetUsersAsync(string? search = null, string? role = null, int pageNumber = 1, int pageSize = 20, CancellationToken ct = default)
    {
        AttachBearerToken();
        var url = $"admin/users?pageNumber={pageNumber}&pageSize={pageSize}";
        if (!string.IsNullOrWhiteSpace(search)) url += $"&search={Uri.EscapeDataString(search)}";
        if (!string.IsNullOrWhiteSpace(role)) url += $"&role={Uri.EscapeDataString(role)}";

        var response = await _httpClient.GetAsync(url, ct);
        if (!response.IsSuccessStatusCode)
            return null;

        var json = await response.Content.ReadAsStringAsync(ct);
        return JsonSerializer.Deserialize<PagedResult<AdminUserListItemDto>>(json, JsonOptions);
    }

    public async Task<AdminUserDetailDto?> GetUserByIdAsync(Guid id, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.GetAsync($"admin/users/{id}", ct);
        if (!response.IsSuccessStatusCode)
            return null;

        var json = await response.Content.ReadAsStringAsync(ct);
        return JsonSerializer.Deserialize<AdminUserDetailDto>(json, JsonOptions);
    }

    public async Task<(CreateStaffUserResultDto? Result, string? ErrorMessage)> CreateStaffUserAsync(CreateStaffUserDto dto, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(dto);
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PostAsync("admin/users/staff", content, ct);
        if (!response.IsSuccessStatusCode)
        {
            var err = await ExtractErrorMessageAsync(response, "Müəllim hesabı yaradılarkən xəta baş verdi.", ct);
            return (null, err);
        }

        var json = await response.Content.ReadAsStringAsync(ct);
        var parsed = JsonSerializer.Deserialize<CreateStaffUserResultDto>(json, JsonOptions);
        return (parsed, parsed == null ? "Cavab oxunmadı." : null);
    }

    public async Task<(bool Success, string? ErrorMessage)> GrantUserProAsync(Guid id, int months, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(new GrantProDto(months));
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PostAsync($"admin/users/{id}/grant-pro", content, ct);
        if (response.IsSuccessStatusCode)
            return (true, null);

        var err = await ExtractErrorMessageAsync(response, "Pro statusu verilə bilmədi.", ct);
        return (false, err);
    }

    public async Task<(bool Success, string? ErrorMessage)> RevokeUserProAsync(Guid id, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.PostAsync($"admin/users/{id}/revoke-pro", null, ct);
        if (response.IsSuccessStatusCode)
            return (true, null);

        var err = await ExtractErrorMessageAsync(response, "Pro statusu ləğv edilə bilmədi.", ct);
        return (false, err);
    }

    public async Task<(bool Success, string? ErrorMessage)> ApproveInstructorAsync(Guid id, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.PostAsync($"admin/users/{id}/approve-instructor", null, ct);
        if (response.IsSuccessStatusCode)
            return (true, null);

        var err = await ExtractErrorMessageAsync(response, "Müəllim hesabı təsdiqlənə bilmədi.", ct);
        return (false, err);
    }

    public async Task<Guid?> CreateUserAsync(CreateAdminUserDto dto, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(dto);
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PostAsync("admin/users", content, ct);
        if (!response.IsSuccessStatusCode) return null;
        var resultJson = await response.Content.ReadAsStringAsync(ct);
        if (Guid.TryParse(resultJson.Trim('"'), out var id)) return id;
        return null;
    }

    public async Task<(bool Success, string? ErrorMessage)> UpdateUserAsync(Guid id, UpdateAdminUserDto dto, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(dto);
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PutAsync($"admin/users/{id}", content, ct);
        return await ToOutcomeAsync(response, "İstifadəçi yenilənərkən xəta baş verdi.", ct);
    }

    public async Task<(bool Success, string? ErrorMessage)> DeleteUserAsync(Guid id, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.DeleteAsync($"admin/users/{id}", ct);
        return await ToOutcomeAsync(response, "İstifadəçi silinərkən xəta baş verdi.", ct);
    }

    public async Task<(bool Success, string? ErrorMessage)> ToggleUserLockAsync(Guid id, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.PostAsync($"admin/users/{id}/toggle-lock", null, ct);
        if (response.IsSuccessStatusCode)
            return (true, null);

        var err = await ExtractErrorMessageAsync(response, "İstifadəçinin blok vəziyyəti dəyişdirilə bilmədi.", ct);
        return (false, err);
    }

    public async Task<(bool Success, string? ErrorMessage)> ResetUserPasswordAsync(Guid id, string newPassword, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(new { newPassword });
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PostAsync($"admin/users/{id}/reset-password", content, ct);
        return await ToOutcomeAsync(response, "Şifrə sıfırlanarkən xəta baş verdi.", ct);
    }

    public async Task<(bool Success, string? ErrorMessage)> AssignUserRolesAsync(Guid id, IReadOnlyList<string> roles, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(new { roles });
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PutAsync($"admin/users/{id}/roles", content, ct);
        return await ToOutcomeAsync(response, "Rollar təyin edilərkən xəta baş verdi.", ct);
    }

    // ==========================================
    // 6. AUDIT LOGS
    // ==========================================

    public async Task<PagedResult<AuditLogDto>?> GetAuditLogsAsync(
        int pageNumber = 1,
        int pageSize = 20,
        string? action = null,
        DateTime? from = null,
        DateTime? to = null,
        string? user = null,
        CancellationToken ct = default)
    {
        AttachBearerToken();
        var url = $"admin/audit-logs?pageNumber={pageNumber}&pageSize={pageSize}";
        if (!string.IsNullOrWhiteSpace(action)) url += $"&action={Uri.EscapeDataString(action)}";
        if (from.HasValue) url += $"&from={Uri.EscapeDataString(from.Value.ToString("O"))}";
        if (to.HasValue) url += $"&to={Uri.EscapeDataString(to.Value.ToString("O"))}";
        if (!string.IsNullOrWhiteSpace(user)) url += $"&user={Uri.EscapeDataString(user)}";

        var response = await _httpClient.GetAsync(url, ct);
        if (!response.IsSuccessStatusCode)
            return null;

        var json = await response.Content.ReadAsStringAsync(ct);
        return JsonSerializer.Deserialize<PagedResult<AuditLogDto>>(json, JsonOptions);
    }

    // ==========================================
    // 6B. ANNOUNCEMENTS (ELANLAR)
    // ==========================================

    public async Task<PagedResult<AnnouncementDto>?> GetAnnouncementsAsync(Guid? cohortId = null, int page = 1, int pageSize = 20, CancellationToken ct = default)
    {
        AttachBearerToken();
        var url = $"v1/announcements?page={page}&pageSize={pageSize}";
        if (cohortId.HasValue) url += $"&cohortId={cohortId.Value}";

        var response = await _httpClient.GetAsync(url, ct);
        if (!response.IsSuccessStatusCode)
            return null;

        var json = await response.Content.ReadAsStringAsync(ct);
        return JsonSerializer.Deserialize<PagedResult<AnnouncementDto>>(json, JsonOptions);
    }

    public async Task<(AnnouncementDto? Result, string? ErrorMessage)> CreateAnnouncementAsync(CreateAnnouncementDto dto, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(dto);
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PostAsync("v1/announcements", content, ct);
        if (!response.IsSuccessStatusCode)
        {
            var err = await ExtractErrorMessageAsync(response, "Elan yaradılarkən xəta baş verdi.", ct);
            return (null, err);
        }

        var json = await response.Content.ReadAsStringAsync(ct);
        var parsed = JsonSerializer.Deserialize<AnnouncementDto>(json, JsonOptions);
        return (parsed, parsed == null ? "Cavab oxunmadı." : null);
    }

    public async Task<(bool Success, string? ErrorMessage)> DeleteAnnouncementAsync(Guid id, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.DeleteAsync($"v1/announcements/{id}", ct);
        if (response.IsSuccessStatusCode)
            return (true, null);

        var err = await ExtractErrorMessageAsync(response, "Elan silinərkən xəta baş verdi.", ct);
        return (false, err);
    }

    // ==========================================
    // 7. GRADEBOOK & LEADERBOARD
    // ==========================================

    public async Task<CourseGradebookDto?> GetGradebookAsync(Guid courseId, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.GetAsync($"courses/{courseId}/gradebook", ct);
        if (!response.IsSuccessStatusCode)
            return null;

        var json = await response.Content.ReadAsStringAsync(ct);
        return JsonSerializer.Deserialize<CourseGradebookDto>(json, JsonOptions);
    }

    public async Task<(byte[] Bytes, string ContentType, string FileName)?> DownloadGradebookExcelAsync(Guid courseId, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.GetAsync($"courses/{courseId}/gradebook/export-excel", ct);
        if (!response.IsSuccessStatusCode)
            return null;

        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        var contentType = response.Content.Headers.ContentType?.ToString() ?? "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        var fileName = response.Content.Headers.ContentDisposition?.FileNameStar 
            ?? response.Content.Headers.ContentDisposition?.FileName 
            ?? $"Gradebook_{courseId}.xlsx";

        fileName = fileName.Trim('"');
        return (bytes, contentType, fileName);
    }

    public async Task<IReadOnlyList<LeaderboardEntryDto>?> GetLeaderboardAsync(int top = 10, CancellationToken ct = default)
    {
        var response = await _httpClient.GetAsync($"gamification/leaderboard?top={top}", ct);
        if (!response.IsSuccessStatusCode)
            return null;

        var json = await response.Content.ReadAsStringAsync(ct);
        return JsonSerializer.Deserialize<IReadOnlyList<LeaderboardEntryDto>>(json, JsonOptions);
    }

    // ==========================================
    // ACCOUNT (Profilim) - P1
    // ==========================================

    public async Task<AdminAccountProfileDto?> GetMyProfileAsync(CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.GetAsync("account/me", ct);
        if (!response.IsSuccessStatusCode)
            return null;

        var json = await response.Content.ReadAsStringAsync(ct);
        return JsonSerializer.Deserialize<AdminAccountProfileDto>(json, JsonOptions);
    }

    public async Task<AdminAccountProfileDto?> UpdateMyProfileAsync(AdminUpdateProfileRequest request, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(new
        {
            firstName = request.FirstName,
            lastName = request.LastName,
            phoneNumber = request.PhoneNumber,
            bio = request.Bio
        });
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PutAsync("account/profile", content, ct);
        if (!response.IsSuccessStatusCode)
            return null;

        var json = await response.Content.ReadAsStringAsync(ct);
        return JsonSerializer.Deserialize<AdminAccountProfileDto>(json, JsonOptions);
    }

    public async Task<AdminChangePasswordResponse> ChangeMyPasswordAsync(AdminChangePasswordRequest request, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(new
        {
            currentPassword = request.CurrentPassword,
            newPassword = request.NewPassword,
            confirmNewPassword = request.ConfirmNewPassword,
            currentRefreshToken = request.CurrentRefreshToken
        });
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PutAsync("account/password", content, ct);
        if (!response.IsSuccessStatusCode)
        {
            var err = await ExtractErrorMessageAsync(response, "Şifrə dəyişdirilə bilmədi. Cari şifrəni yoxlayın.", ct);
            return new AdminChangePasswordResponse(false, ErrorMessage: err);
        }

        var rotated = new AdminChangePasswordResponse(true, RefreshToken: RefreshTokenCookie.Read(response));
        var json = await response.Content.ReadAsStringAsync(ct);
        if (string.IsNullOrWhiteSpace(json))
            return rotated;

        try
        {
            var parsed = JsonSerializer.Deserialize<AdminChangePasswordResponse>(json, JsonOptions);
            return parsed != null ? parsed with { Success = true, RefreshToken = rotated.RefreshToken } : rotated;
        }
        catch
        {
            return rotated;
        }
    }

    public async Task<(string? AvatarUrl, string? ErrorMessage)> UploadMyAvatarAsync(
        Stream content, string fileName, string contentType, CancellationToken ct = default)
    {
        AttachBearerToken();
        using var form = new MultipartFormDataContent();
        using var streamContent = new StreamContent(content);
        if (!string.IsNullOrWhiteSpace(contentType))
        {
            streamContent.Headers.TryAddWithoutValidation("Content-Type", contentType);
        }
        form.Add(streamContent, "file", string.IsNullOrWhiteSpace(fileName) ? "avatar.png" : Path.GetFileName(fileName));

        var response = await _httpClient.PostAsync("account/avatar", form, ct);
        if (!response.IsSuccessStatusCode)
        {
            var err = await ExtractErrorMessageAsync(response, "Profil şəkli yüklənə bilmədi.", ct);
            return (null, err);
        }

        var json = await response.Content.ReadAsStringAsync(ct);
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("avatarUrl", out var prop))
                return (prop.GetString(), null);
        }
        catch
        {
            // ignore parse fallback
        }

        return (null, null);
    }

    public async Task<(bool Success, string? ErrorMessage)> DeleteMyAvatarAsync(CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.DeleteAsync("account/avatar", ct);
        if (response.IsSuccessStatusCode)
            return (true, null);

        var err = await ExtractErrorMessageAsync(response, "Profil şəkli silinə bilmədi.", ct);
        return (false, err);
    }

    public async Task<(byte[] Bytes, string ContentType)?> GetAvatarBytesAsync(string avatarUrl, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(avatarUrl) || _httpClient.BaseAddress == null)
            return null;

        if (!avatarUrl.StartsWith("/media/avatars/", StringComparison.OrdinalIgnoreCase))
            return null;

        var origin = new Uri(_httpClient.BaseAddress.GetLeftPart(UriPartial.Authority));
        var targetUri = new Uri(origin, avatarUrl);

        var response = await _httpClient.GetAsync(targetUri, ct);
        if (!response.IsSuccessStatusCode)
            return null;

        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        var contentType = response.Content.Headers.ContentType?.MediaType ?? "application/octet-stream";
        return (bytes, contentType);
    }

    private static async Task<(bool Success, string? ErrorMessage)> ToOutcomeAsync(HttpResponseMessage response, string fallback, CancellationToken ct) =>
        response.IsSuccessStatusCode ? (true, null) : (false, await ExtractProblemMessageAsync(response, fallback, ct));

    private static async Task<string> ExtractProblemMessageAsync(HttpResponseMessage response, string fallback, CancellationToken ct)
    {
        var raw = await response.Content.ReadAsStringAsync(ct);
        if (string.IsNullOrWhiteSpace(raw))
            return $"{fallback} (HTTP {(int)response.StatusCode})";

        try
        {
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;
            var detail = TryGetString(root, "detail") ?? FirstValidationError(root);
            var code = TryGetString(root, "code") ?? TryGetString(root, "title");
            var message = detail ?? code ?? fallback;
            return code != null && message != code ? $"{message} [{code}]" : message;
        }
        catch (JsonException)
        {
            return raw.Length <= 300 ? raw : fallback;
        }
    }

    private static string? TryGetString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()
            : null;

    private static string? FirstValidationError(JsonElement root)
    {
        if (!root.TryGetProperty("errors", out var errors) || errors.ValueKind != JsonValueKind.Object)
            return null;

        foreach (var prop in errors.EnumerateObject())
        {
            if (prop.Value.ValueKind == JsonValueKind.Array && prop.Value.GetArrayLength() > 0
                && prop.Value[0].ValueKind == JsonValueKind.String)
                return prop.Value[0].GetString();
        }

        return null;
    }

    private static async Task<string> ExtractErrorMessageAsync(HttpResponseMessage response, string fallback, CancellationToken ct)
    {
        var raw = await response.Content.ReadAsStringAsync(ct);
        if (string.IsNullOrWhiteSpace(raw))
            return $"{fallback} (HTTP {(int)response.StatusCode})";

        try
        {
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;
            if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in errors.EnumerateObject())
                {
                    if (prop.Value.ValueKind == JsonValueKind.Array && prop.Value.GetArrayLength() > 0)
                    {
                        var first = prop.Value[0].GetString();
                        if (!string.IsNullOrWhiteSpace(first))
                            return first;
                    }
                }
            }

            if (root.TryGetProperty("detail", out var detail) && !string.IsNullOrWhiteSpace(detail.GetString()))
                return detail.GetString()!;

            if (root.TryGetProperty("title", out var title) && !string.IsNullOrWhiteSpace(title.GetString()))
                return title.GetString()!;
        }
        catch
        {
            // Non-JSON payload
        }

        return raw.Length <= 300 ? raw : fallback;
    }
}
