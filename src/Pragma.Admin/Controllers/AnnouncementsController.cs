using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pragma.Admin.Models;
using Pragma.Admin.Services;
using Pragma.Application.DTOs.Announcements;
using Pragma.Domain.Enums;

namespace Pragma.Admin.Controllers;

[Authorize(Roles = UserRoles.Admin)]
public class AnnouncementsController : Controller
{
    private readonly IPragmaApiClient _apiClient;

    public AnnouncementsController(IPragmaApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    [HttpGet]
    public async Task<IActionResult> Index(Guid? cohortId = null, int page = 1)
    {
        var announcementsTask = _apiClient.GetAnnouncementsAsync(cohortId, page, 20);
        var cohortsTask = _apiClient.GetCohortsAsync(pageSize: 100);

        await Task.WhenAll(announcementsTask, cohortsTask);

        var vm = new AnnouncementListViewModel
        {
            Announcements = await announcementsTask ?? new([], 0, page, 20),
            Cohorts = (await cohortsTask)?.Items ?? [],
            CohortId = cohortId
        };

        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var cohorts = await _apiClient.GetCohortsAsync(pageSize: 100);
        ViewBag.Cohorts = cohorts?.Items ?? [];
        return View(new CreateAnnouncementViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateAnnouncementViewModel model)
    {
        var isCohortScope = string.Equals(model.Scope, "Cohort", StringComparison.OrdinalIgnoreCase);
        if (isCohortScope && !model.CohortId.HasValue)
        {
            ModelState.AddModelError(nameof(model.CohortId), "Kohort elanı üçün kohort seçilməlidir.");
        }

        if (!ModelState.IsValid)
        {
            var cohorts = await _apiClient.GetCohortsAsync(pageSize: 100);
            ViewBag.Cohorts = cohorts?.Items ?? [];
            return View(model);
        }

        var dto = new CreateAnnouncementDto(
            Title: model.Title.Trim(),
            Content: model.Content.Trim(),
            CohortId: isCohortScope ? model.CohortId : null,
            IsPinned: model.IsPinned
        );

        var (result, errorMessage) = await _apiClient.CreateAnnouncementAsync(dto);
        if (result == null)
        {
            var msg = string.IsNullOrWhiteSpace(errorMessage) ? "Elan yaradılarkən xəta baş verdi." : errorMessage;
            if (TempData != null) TempData["Error"] = msg;
            ModelState.AddModelError(string.Empty, msg);
            var cohorts = await _apiClient.GetCohortsAsync(pageSize: 100);
            ViewBag.Cohorts = cohorts?.Items ?? [];
            return View(model);
        }

        if (TempData != null) TempData["Success"] = "Elan uğurla paylaşıldı!";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        var (success, errorMessage) = await _apiClient.DeleteAnnouncementAsync(id);
        if (success)
        {
            if (TempData != null) TempData["Success"] = "Elan uğurla silindi.";
        }
        else
        {
            if (TempData != null) TempData["Error"] = errorMessage ?? "Elan silinərkən xəta baş verdi.";
        }

        return RedirectToAction(nameof(Index));
    }
}
