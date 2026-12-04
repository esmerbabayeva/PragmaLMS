using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pragma.Admin.Models;
using Pragma.Admin.Services;
using Pragma.Domain.Enums;

namespace Pragma.Admin.Controllers;

[Authorize(Roles = UserRoles.Admin)]
public class DashboardController : Controller
{
    private readonly IPragmaApiClient _apiClient;

    public DashboardController(IPragmaApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    [HttpGet]
    [Route("")]
    [Route("Dashboard")]
    [Route("Dashboard/Index")]
    public async Task<IActionResult> Index()
    {
        var coursesTask = _apiClient.GetCoursesAsync(pageSize: 50);
        var categoriesTask = _apiClient.GetCategoriesAsync();
        var leaderboardTask = _apiClient.GetLeaderboardAsync(top: 5);
        var statsTask = _apiClient.GetSystemStatisticsAsync();

        await Task.WhenAll(coursesTask, categoriesTask, leaderboardTask, statsTask);

        var courses = await coursesTask;
        var categories = await categoriesTask;
        var leaderboard = await leaderboardTask;
        var stats = await statsTask;

        var vm = new DashboardViewModel
        {
            TotalCourses = stats?.TotalCourses ?? courses?.TotalCount ?? 0,
            PublishedCourses = stats?.PublishedCourses ?? courses?.Items.Count(c => c.Status == CourseStatus.Published) ?? 0,
            TotalCategories = stats?.TotalCategories ?? categories?.Count ?? 0,
            TotalUsers = stats?.TotalUsers ?? 0,
            TotalStudents = stats?.TotalStudents ?? 0,
            TotalTeachers = stats?.TotalTeachers ?? 0,
            TotalInstructors = stats?.TotalInstructors ?? 0,
            TotalEnrollments = stats?.TotalEnrollments ?? 0,
            TotalCompletedCourses = stats?.TotalCompletedCourses ?? 0,
            AverageScore = stats?.AverageScore ?? 0m,
            RecentCourses = courses?.Items.Take(6).ToList() ?? [],
            TopStudents = leaderboard ?? []
        };

        return View(vm);
    }

    [HttpGet]
    [Route("Dashboard/ExportExcel")]
    public async Task<IActionResult> ExportExcel()
    {
        var report = await _apiClient.DownloadSystemReportExcelAsync();
        if (report == null)
        {
            TempData["Error"] = "Sistem hesabatını endirmək mümkün olmadı.";
            return RedirectToAction(nameof(Index));
        }

        return File(report.Value.Bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", report.Value.FileName);
    }
}
