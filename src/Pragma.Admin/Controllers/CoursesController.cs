using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pragma.Admin.Models;
using Pragma.Admin.Services;
using Pragma.Application.Common;
using Pragma.Application.DTOs.Courses;
using Pragma.Application.DTOs.Lessons;
using Pragma.Application.DTOs.Modules;
using Pragma.Domain.Enums;

namespace Pragma.Admin.Controllers;

[Authorize(Roles = UserRoles.Admin)]
public class CoursesController : Controller
{
    private readonly IPragmaApiClient _apiClient;

    public CoursesController(IPragmaApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? search = null, int page = 1)
    {
        var courses = await _apiClient.GetCoursesAsync(search, page, pageSize: 50);
        var categories = await _apiClient.GetCategoriesAsync();
        ViewData["Search"] = search;
        var viewModel = new CourseListViewModel
        {
            Courses = courses ?? new PagedResult<CourseSummaryDto>([], 0, page, 50),
            Categories = categories ?? [],
            NewCourse = new CreateCourseViewModel()
        };
        return View(viewModel);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind(Prefix = "NewCourse")] CreateCourseViewModel model)
    {
        if (!ModelState.IsValid)
        {
            var errors = string.Join(" | ", ModelState
                .Where(kv => kv.Value?.Errors.Count > 0)
                .SelectMany(kv => kv.Value!.Errors.Select(e => $"{kv.Key}: {e.ErrorMessage}")));
            TempData["Error"] = string.IsNullOrWhiteSpace(errors)
                ? "Məlumatları düzgün doldurun."
                : $"Məlumatları düzgün doldurun ({errors})";
            return RedirectToAction(nameof(Index));
        }

        var translations = new List<CourseTranslationDto>();
        if (!string.IsNullOrWhiteSpace(model.TitleEn))
        {
            translations.Add(new CourseTranslationDto("en", model.TitleEn, model.ShortDescriptionEn, model.DescriptionEn));
        }
        if (!string.IsNullOrWhiteSpace(model.TitleRu))
        {
            translations.Add(new CourseTranslationDto("ru", model.TitleRu, model.ShortDescriptionRu, model.DescriptionRu));
        }

        var dto = new CreateCourseDto(
            Title: model.Title,
            ShortDescription: model.ShortDescription,
            Description: model.Description,
            Price: model.Price,
            IsFree: model.IsFree,
            Level: model.Level,
            CategoryId: model.CategoryId,
            ThumbnailUrl: model.ThumbnailUrl,
            Translations: translations
        );

        var id = await _apiClient.CreateCourseAsync(dto);
        if (id.HasValue)
            TempData["Success"] = "Yeni kurs uğurla yaradıldı və tərcümələri əlavə edildi!";
        else
            TempData["Error"] = "Kurs yaradılarkən xəta baş verdi.";

        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Details(Guid id)
    {
        var course = await _apiClient.GetCourseByIdAsync(id);
        if (course == null)
        {
            TempData["Error"] = "Kurs tapılmadı.";
            return RedirectToAction(nameof(Index));
        }

        return View(course);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(Guid id)
    {
        var courseTask = _apiClient.GetCourseByIdAsync(id);
        var categoriesTask = _apiClient.GetCategoriesAsync();
        var cohortsTask = _apiClient.GetCohortsAsync(courseId: id, pageSize: 20);

        await Task.WhenAll(courseTask, categoriesTask, cohortsTask);

        var course = await courseTask;
        if (course == null)
        {
            if (TempData != null) TempData["Error"] = "Kurs tapılmadı.";
            return RedirectToAction(nameof(Index));
        }

        var categories = await categoriesTask ?? [];
        var cohorts = (await cohortsTask)?.Items ?? [];
        var hasActiveCohorts = cohorts.Any(c => c.Status == CohortStatus.Active || c.Status == CohortStatus.Upcoming);
        var isPublished = course.Status == CourseStatus.Published;

        var az = course.Translations?.FirstOrDefault(t => t.Language.Equals("az", StringComparison.OrdinalIgnoreCase));
        var en = course.Translations?.FirstOrDefault(t => t.Language.Equals("en", StringComparison.OrdinalIgnoreCase));
        var ru = course.Translations?.FirstOrDefault(t => t.Language.Equals("ru", StringComparison.OrdinalIgnoreCase));

        var normalizedLevel = Enum.IsDefined(course.Level) ? course.Level : CourseLevel.Beginner;
        var normalizedDeliveryMode = Enum.IsDefined(course.DeliveryMode) ? course.DeliveryMode : DeliveryMode.SelfPaced;
        var normalizedStatus = Enum.IsDefined(course.Status) ? course.Status : CourseStatus.Draft;

        var vm = new EditCourseViewModel
        {
            Id = course.Id,
            Title = az?.Title ?? course.Title,
            ShortDescription = az?.ShortDescription ?? course.ShortDescription,
            Description = az?.Description ?? course.Description,
            TitleEn = en?.Title,
            ShortDescriptionEn = en?.ShortDescription,
            DescriptionEn = en?.Description,
            TitleRu = ru?.Title,
            ShortDescriptionRu = ru?.ShortDescription,
            DescriptionRu = ru?.Description,
            Price = course.IsFree ? 0 : course.Price,
            IsFree = course.IsFree,
            Level = normalizedLevel,
            CategoryId = course.CategoryId,
            ThumbnailUrl = course.ThumbnailUrl,
            Status = normalizedStatus,
            DeliveryMode = normalizedDeliveryMode,
            IsPro = course.IsPro,
            IsPublishedOrHasActiveCohorts = isPublished || hasActiveCohorts,
            EditWarningMessage = BuildEditWarning(isPublished, hasActiveCohorts)
        };

        ViewBag.Categories = categories;
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, EditCourseViewModel model)
    {
        if (id != model.Id)
        {
            model.Id = id;
        }

        if (model.IsFree)
        {
            model.Price = 0;
        }
        else if (model.Price < 0)
        {
            ModelState.AddModelError(nameof(model.Price), "Qiymət mənfi ola bilməz.");
        }

        if (!string.IsNullOrWhiteSpace(model.ThumbnailUrl))
        {
            var isValidUri = Uri.TryCreate(model.ThumbnailUrl.Trim(), UriKind.Absolute, out var parsedUri)
                && (parsedUri.Scheme == Uri.UriSchemeHttp || parsedUri.Scheme == Uri.UriSchemeHttps);
            if (!isValidUri)
            {
                ModelState.AddModelError(nameof(model.ThumbnailUrl), "Thumbnail URL düzgün http:// və ya https:// formatında olmalıdır.");
            }
        }

        if (!ModelState.IsValid)
        {
            ViewBag.Categories = await _apiClient.GetCategoriesAsync() ?? [];
            return View(model);
        }

        var translations = new List<CourseTranslationDto>
        {
            new("az", model.Title.Trim(), model.ShortDescription?.Trim(), model.Description?.Trim())
        };
        if (!string.IsNullOrWhiteSpace(model.TitleEn))
        {
            translations.Add(new CourseTranslationDto("en", model.TitleEn.Trim(), model.ShortDescriptionEn?.Trim(), model.DescriptionEn?.Trim()));
        }
        if (!string.IsNullOrWhiteSpace(model.TitleRu))
        {
            translations.Add(new CourseTranslationDto("ru", model.TitleRu.Trim(), model.ShortDescriptionRu?.Trim(), model.DescriptionRu?.Trim()));
        }

        var dto = new UpdateCourseDto(
            Title: model.Title.Trim(),
            ShortDescription: model.ShortDescription?.Trim(),
            Description: model.Description?.Trim(),
            ThumbnailUrl: string.IsNullOrWhiteSpace(model.ThumbnailUrl) ? null : model.ThumbnailUrl.Trim(),
            Price: model.IsFree ? 0 : model.Price,
            IsFree: model.IsFree,
            Level: model.Level,
            CategoryId: model.CategoryId,
            Status: model.Status,
            Translations: translations,
            DeliveryMode: model.DeliveryMode,
            IsPro: model.IsPro
        );

        var (success, errorMessage) = await _apiClient.UpdateCourseAsync(id, dto);
        if (!success)
        {
            var msg = string.IsNullOrWhiteSpace(errorMessage) ? "Kurs yenilənərkən xəta baş verdi." : errorMessage;
            if (TempData != null) TempData["Error"] = msg;
            ModelState.AddModelError(string.Empty, msg);
            ViewBag.Categories = await _apiClient.GetCategoriesAsync() ?? [];
            return View(model);
        }

        if (TempData != null) TempData["Success"] = "Kurs məlumatları uğurla yeniləndi!";
        return RedirectToAction(nameof(Details), new { id });
    }

    private static string? BuildEditWarning(bool isPublished, bool hasActiveCohorts)
    {
        if (isPublished && hasActiveCohorts)
            return "Diqqət: Bu kurs artıq dərc edilib (Published) və aktiv/planlaşdırılmış kohortları mövcuddur. Dəyişikliklər tələbələrə dərhal görünəcək.";
        if (isPublished)
            return "Diqqət: Bu kurs artıq dərc edilib (Published). Dəyişikliklər ictimai kataloqda dərhal əks olunacaq.";
        if (hasActiveCohorts)
            return "Diqqət: Bu kursun aktiv və ya planlaşdırılmış kohortları mövcuddur.";
        return null;
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Publish(Guid id, string? returnTo = null)
    {
        var (success, errorMessage) = await _apiClient.PublishCourseAsync(id);
        if (success)
            TempData["Success"] = "Kurs uğurla dərc edildi (Published)! Tələbələr artıq qeydiyyatdan keçə bilər.";
        else
            TempData["Error"] = errorMessage ?? "Kurs dərc edilərkən xəta baş verdi.";

        if (string.Equals(returnTo, "Details", StringComparison.OrdinalIgnoreCase))
            return RedirectToAction(nameof(Details), new { id });

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Unpublish(Guid id, string? returnTo = null)
    {
        var (success, errorMessage) = await _apiClient.UnpublishCourseAsync(id);
        if (success)
            TempData["Success"] = "Kurs qaralama rejiminə (Draft) keçirildi.";
        else
            TempData["Error"] = errorMessage ?? "Əməliyyat uğursuz oldu.";

        if (string.Equals(returnTo, "Details", StringComparison.OrdinalIgnoreCase))
            return RedirectToAction(nameof(Details), new { id });

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateModule(Guid courseId, CreateModuleDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Title))
        {
            TempData["Error"] = "Fəslin adı mütləq daxil edilməlidir.";
            return RedirectToAction(nameof(Details), new { id = courseId });
        }

        var id = await _apiClient.CreateModuleAsync(courseId, dto);
        if (id.HasValue)
            TempData["Success"] = "Fəsil uğurla əlavə edildi.";
        else
            TempData["Error"] = "Fəsil əlavə edilərkən xəta baş verdi.";

        return RedirectToAction(nameof(Details), new { id = courseId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditModule(Guid courseId, Guid moduleId, UpdateModuleDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Title))
        {
            TempData["Error"] = "Fəslin adı mütləq daxil edilməlidir.";
            return RedirectToAction(nameof(Details), new { id = courseId });
        }

        var success = await _apiClient.UpdateModuleAsync(courseId, moduleId, dto);
        if (success)
            TempData["Success"] = "Fəsil uğurla yeniləndi.";
        else
            TempData["Error"] = "Fəsil yenilənərkən xəta baş verdi.";

        return RedirectToAction(nameof(Details), new { id = courseId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteModule(Guid courseId, Guid moduleId)
    {
        var success = await _apiClient.DeleteModuleAsync(courseId, moduleId);
        if (success)
            TempData["Success"] = "Fəsil və tərkibindəki dərslər uğurla silindi.";
        else
            TempData["Error"] = "Fəsil silinərkən xəta baş verdi.";

        return RedirectToAction(nameof(Details), new { id = courseId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateLesson(Guid courseId, Guid moduleId, CreateLessonDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Title))
        {
            TempData["Error"] = "Dərsin adı mütləq daxil edilməlidir.";
            return RedirectToAction(nameof(Details), new { id = courseId });
        }

        var id = await _apiClient.CreateLessonAsync(courseId, moduleId, dto);
        if (id.HasValue)
            TempData["Success"] = "Dərs uğurla əlavə edildi.";
        else
            TempData["Error"] = "Dərs əlavə edilərkən xəta baş verdi.";

        return RedirectToAction(nameof(Details), new { id = courseId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditLesson(Guid courseId, Guid moduleId, Guid lessonId, UpdateLessonDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Title))
        {
            TempData["Error"] = "Dərsin adı mütləq daxil edilməlidir.";
            return RedirectToAction(nameof(Details), new { id = courseId });
        }

        var success = await _apiClient.UpdateLessonAsync(courseId, moduleId, lessonId, dto);
        if (success)
            TempData["Success"] = "Dərs uğurla yeniləndi.";
        else
            TempData["Error"] = "Dərs yenilənərkən xəta baş verdi.";

        return RedirectToAction(nameof(Details), new { id = courseId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteLesson(Guid courseId, Guid moduleId, Guid lessonId)
    {
        var success = await _apiClient.DeleteLessonAsync(courseId, moduleId, lessonId);
        if (success)
            TempData["Success"] = "Dərs uğurla silindi.";
        else
            TempData["Error"] = "Dərs silinərkən xəta baş verdi.";

        return RedirectToAction(nameof(Details), new { id = courseId });
    }

    [HttpGet]
    public async Task<IActionResult> Gradebook(Guid id)
    {
        var gradebook = await _apiClient.GetGradebookAsync(id);
        if (gradebook == null)
        {
            TempData["Error"] = "Kurs və ya Qiymət jurnalı tapılmadı.";
            return RedirectToAction(nameof(Index));
        }

        return View(gradebook);
    }

    [HttpGet]
    public async Task<IActionResult> ExportExcel(Guid id)
    {
        var file = await _apiClient.DownloadGradebookExcelAsync(id);
        if (file == null)
        {
            TempData["Error"] = "Excel faylı generasiya edilərkən xəta baş verdi.";
            return RedirectToAction(nameof(Gradebook), new { id });
        }

        return File(file.Value.Bytes, file.Value.ContentType, file.Value.FileName);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        var success = await _apiClient.DeleteCourseAsync(id);
        if (success)
        {
            if (TempData != null) TempData["Success"] = "Kurs uğurla silindi.";
        }
        else
        {
            if (TempData != null) TempData["Error"] = "Aktiv kohortu və ya qeydiyyatlı tələbəsi olan kurs silinə bilməz.";
        }

        return RedirectToAction(nameof(Index));
    }
}
