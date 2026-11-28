using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Admin;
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

    public async Task<AuthResponseDto?> LoginAsync(string email, string password, CancellationToken ct = default)
    {
        var payload = JsonSerializer.Serialize(new { email, password });
        var content = new StringContent(payload, Encoding.UTF8, "application/json");

        var response = await _httpClient.PostAsync("auth/login", content, ct);
        if (!response.IsSuccessStatusCode)
            return null;

        var json = await response.Content.ReadAsStringAsync(ct);
        return JsonSerializer.Deserialize<AuthResponseDto>(json, JsonOptions);
    }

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

    public async Task<bool> PublishCourseAsync(Guid id, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.PutAsync($"courses/{id}/publish", null, ct);
        return response.IsSuccessStatusCode;
    }

    public async Task<bool> UnpublishCourseAsync(Guid id, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.PutAsync($"courses/{id}/unpublish", null, ct);
        return response.IsSuccessStatusCode;
    }

    public async Task<bool> DeleteCourseAsync(Guid id, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.DeleteAsync($"courses/{id}", ct);
        return response.IsSuccessStatusCode;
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

    public async Task<bool> UpdateModuleAsync(Guid courseId, Guid moduleId, UpdateModuleDto dto, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(dto);
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PutAsync($"courses/{courseId}/modules/{moduleId}", content, ct);
        return response.IsSuccessStatusCode;
    }

    public async Task<bool> DeleteModuleAsync(Guid courseId, Guid moduleId, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.DeleteAsync($"courses/{courseId}/modules/{moduleId}", ct);
        return response.IsSuccessStatusCode;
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

    public async Task<bool> UpdateLessonAsync(Guid courseId, Guid moduleId, Guid lessonId, UpdateLessonDto dto, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(dto);
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PutAsync($"courses/{courseId}/modules/{moduleId}/lessons/{lessonId}", content, ct);
        return response.IsSuccessStatusCode;
    }

    public async Task<bool> DeleteLessonAsync(Guid courseId, Guid moduleId, Guid lessonId, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.DeleteAsync($"courses/{courseId}/modules/{moduleId}/lessons/{lessonId}", ct);
        return response.IsSuccessStatusCode;
    }

    public async Task<IReadOnlyList<CategoryDto>?> GetCategoriesAsync(CancellationToken ct = default)
    {
        var response = await _httpClient.GetAsync("categories", ct);
        if (!response.IsSuccessStatusCode)
            return null;

        var json = await response.Content.ReadAsStringAsync(ct);
        return JsonSerializer.Deserialize<IReadOnlyList<CategoryDto>>(json, JsonOptions);
    }

    public async Task<bool> CreateCategoryAsync(CreateCategoryDto dto, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(dto);
        var content = new StringContent(payload, Encoding.UTF8, "application/json");

        var response = await _httpClient.PostAsync("categories", content, ct);
        return response.IsSuccessStatusCode;
    }

    public async Task<bool> UpdateCategoryAsync(Guid id, CreateCategoryDto dto, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(dto);
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PutAsync($"categories/{id}", content, ct);
        return response.IsSuccessStatusCode;
    }

    public async Task<(bool Success, string? ErrorMessage)> DeleteCategoryAsync(Guid id, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.DeleteAsync($"categories/{id}", ct);
        if (response.IsSuccessStatusCode)
            return (true, null);

        var err = await response.Content.ReadAsStringAsync(ct);
        return (false, string.IsNullOrWhiteSpace(err) ? "Kateqoriya silinə bilmədi." : err);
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

    public async Task<Guid?> CreateCohortAsync(CreateCohortDto dto, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(dto);
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PostAsync("cohorts", content, ct);
        if (!response.IsSuccessStatusCode) return null;
        var resultJson = await response.Content.ReadAsStringAsync(ct);
        if (Guid.TryParse(resultJson.Trim('"'), out var id)) return id;
        return null;
    }

    public async Task<bool> UpdateCohortAsync(Guid id, UpdateCohortDto dto, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(dto);
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PutAsync($"cohorts/{id}", content, ct);
        return response.IsSuccessStatusCode;
    }

    public async Task<bool> DeleteCohortAsync(Guid id, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.DeleteAsync($"cohorts/{id}", ct);
        return response.IsSuccessStatusCode;
    }

    public async Task<bool> EnrollStudentInCohortAsync(Guid cohortId, Guid studentId, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(new { studentId });
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PostAsync($"cohorts/{cohortId}/students", content, ct);
        return response.IsSuccessStatusCode;
    }

    public async Task<bool> ReinstateStudentInCohortAsync(Guid cohortId, Guid studentId, string reason, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(new { reason });
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PostAsync($"cohorts/{cohortId}/students/{studentId}/reinstate", content, ct);
        return response.IsSuccessStatusCode;
    }

    public async Task<bool> AdjustAttendanceAsync(Guid cohortId, Guid studentId, DateOnly date, AttendanceStatus status, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(new
        {
            date = date.ToString("yyyy-MM-dd"),
            entries = new[] { new { studentId, status } }
        });
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PostAsync($"cohorts/{cohortId}/attendance", content, ct);
        return response.IsSuccessStatusCode;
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

    public async Task<bool> AdjustGradeAsync(AdjustGradeDto dto, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(dto);
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PostAsync("admin/grades/adjust", content, ct);
        return response.IsSuccessStatusCode;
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

    public async Task<bool> RevokeCertificateAsync(string code, string reason, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(new { reason });
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PostAsync($"certificates/{Uri.EscapeDataString(code)}/revoke", content, ct);
        return response.IsSuccessStatusCode;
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

    public async Task<bool> UpdateUserAsync(Guid id, UpdateAdminUserDto dto, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(dto);
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PutAsync($"admin/users/{id}", content, ct);
        return response.IsSuccessStatusCode;
    }

    public async Task<bool> DeleteUserAsync(Guid id, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.DeleteAsync($"admin/users/{id}", ct);
        return response.IsSuccessStatusCode;
    }

    public async Task<bool> ToggleUserLockAsync(Guid id, CancellationToken ct = default)
    {
        AttachBearerToken();
        var response = await _httpClient.PostAsync($"admin/users/{id}/toggle-lock", null, ct);
        return response.IsSuccessStatusCode;
    }

    public async Task<bool> ResetUserPasswordAsync(Guid id, string newPassword, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(new { newPassword });
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PostAsync($"admin/users/{id}/reset-password", content, ct);
        return response.IsSuccessStatusCode;
    }

    public async Task<bool> AssignUserRolesAsync(Guid id, IReadOnlyList<string> roles, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(new { roles });
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PutAsync($"admin/users/{id}/roles", content, ct);
        return response.IsSuccessStatusCode;
    }

    // ==========================================
    // 6. AUDIT LOGS
    // ==========================================

    public async Task<PagedResult<AuditLogDto>?> GetAuditLogsAsync(int pageNumber = 1, int pageSize = 20, string? action = null, CancellationToken ct = default)
    {
        AttachBearerToken();
        var url = $"admin/audit-logs?pageNumber={pageNumber}&pageSize={pageSize}";
        if (!string.IsNullOrWhiteSpace(action)) url += $"&action={Uri.EscapeDataString(action)}";

        var response = await _httpClient.GetAsync(url, ct);
        if (!response.IsSuccessStatusCode)
            return null;

        var json = await response.Content.ReadAsStringAsync(ct);
        return JsonSerializer.Deserialize<PagedResult<AuditLogDto>>(json, JsonOptions);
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

    public async Task<bool> ChangeMyPasswordAsync(AdminChangePasswordRequest request, CancellationToken ct = default)
    {
        AttachBearerToken();
        var payload = JsonSerializer.Serialize(new
        {
            currentPassword = request.CurrentPassword,
            newPassword = request.NewPassword,
            confirmNewPassword = request.ConfirmNewPassword
        });
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _httpClient.PutAsync("account/password", content, ct);
        return response.IsSuccessStatusCode;
    }
}
