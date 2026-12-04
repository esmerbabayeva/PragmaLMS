using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pragma.Admin.Models;
using Pragma.Admin.Services;
using Pragma.Application.DTOs.Admin;
using Pragma.Application.DTOs.Cohorts;
using Pragma.Domain.Enums;

namespace Pragma.Admin.Controllers;

[Authorize(Roles = UserRoles.Admin)]
public class CohortsController : Controller
{
    private readonly IPragmaApiClient _apiClient;

    public CohortsController(IPragmaApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    [HttpGet]
    public async Task<IActionResult> Index(Guid? courseId, CohortStatus? status, int pageNumber = 1)
    {
        var cohortsTask = _apiClient.GetCohortsAsync(courseId, null, status, pageNumber, 20);
        var coursesTask = _apiClient.GetCoursesAsync(pageSize: 100);

        await Task.WhenAll(cohortsTask, coursesTask);

        var vm = new CohortListViewModel
        {
            Cohorts = await cohortsTask ?? new([], 0, 1, 20),
            Courses = (await coursesTask)?.Items ?? [],
            CourseId = courseId,
            Status = status
        };

        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var courses = await _apiClient.GetCoursesAsync(pageSize: 100);
        var teachers = await _apiClient.GetUsersAsync(role: UserRoles.Teacher, pageSize: 100);

        ViewBag.Courses = courses?.Items ?? [];
        ViewBag.Teachers = teachers?.Items ?? [];

        return View(new CreateCohortViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateCohortViewModel vm)
    {
        if (vm.QuizWeight + vm.MiniProjectWeight + vm.FinalWeight != 100m)
        {
            ModelState.AddModelError("", "Akademik çəkilərin cəmi mütləq 100% olmalıdır (Quiz + Mini Layihə + Final = 100).");
        }

        if (!ModelState.IsValid)
        {
            var courses = await _apiClient.GetCoursesAsync(pageSize: 100);
            var teachers = await _apiClient.GetUsersAsync(role: UserRoles.Teacher, pageSize: 100);
            ViewBag.Courses = courses?.Items ?? [];
            ViewBag.Teachers = teachers?.Items ?? [];
            return View(vm);
        }

        var dto = new CreateCohortDto(
            CourseId: vm.CourseId,
            TeacherId: vm.TeacherId,
            Name: vm.Name,
            StartDate: vm.StartDate,
            EndDate: vm.EndDate,
            MaxAbsenceLimit: vm.MaxAbsenceLimit,
            LateToAbsenceRatio: vm.LateToAbsenceRatio,
            QuizWeight: vm.QuizWeight,
            MiniProjectWeight: vm.MiniProjectWeight,
            FinalWeight: vm.FinalWeight
        );

        var (id, createError) = await _apiClient.CreateCohortAsync(dto);
        if (id == null)
        {
            if (TempData != null) TempData["Error"] = createError ?? "Kohort yaradılarkən xəta baş verdi.";
            return RedirectToAction(nameof(Index));
        }

        if (TempData != null) TempData["Success"] = "Yeni tədris kohortu uğurla yaradıldı.";
        return RedirectToAction(nameof(Details), new { id = id.Value });
    }

    [HttpGet]
    public async Task<IActionResult> Details(Guid id)
    {
        var cohortTask = _apiClient.GetCohortByIdAsync(id);
        var studentsTask = _apiClient.GetCohortStudentsAsync(id);

        await Task.WhenAll(cohortTask, studentsTask);

        var cohort = await cohortTask;
        if (cohort == null)
        {
            TempData["Error"] = "Kohort tapılmadı.";
            return RedirectToAction(nameof(Index));
        }

        var vm = new CohortDetailViewModel
        {
            Cohort = cohort,
            Students = await studentsTask ?? [],
            NewEnrollment = new EnrollStudentViewModel(),
            AdjustGrade = new AdjustGradeViewModel { CohortId = id }
        };

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EnrollStudent(Guid id, [Bind(Prefix = "NewEnrollment")] EnrollStudentViewModel vm)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Tələbə seçilməyib.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var (ok, error) = await _apiClient.EnrollStudentInCohortAsync(id, vm.StudentId);
        if (!ok)
        {
            TempData["Error"] = error ?? "Tələbəni kohorta qeydiyyatdan keçirmək mümkün olmadı.";
        }
        else
        {
            TempData["Success"] = "Tələbə kohorta uğurla qeydiyyatdan keçirildi.";
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AdjustGrade([Bind(Prefix = "AdjustGrade")] AdjustGradeViewModel vm)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Düzəliş məlumatları natamamdır.";
            return RedirectToAction(nameof(Details), new { id = vm.CohortId });
        }

        var dto = new AdjustGradeDto(
            EnrollmentId: vm.EnrollmentId,
            MiniProjectGrade: vm.MiniProjectGrade,
            FinalGrade: vm.FinalGrade,
            AbsentCount: null,
            LateCount: null,
            Reason: vm.Reason
        );

        var (ok, error) = await _apiClient.AdjustGradeAsync(dto);
        if (!ok)
        {
            TempData["Error"] = error ?? "Bal düzəlişi icra edilə bilmədi.";
        }
        else
        {
            TempData["Success"] = "İnzibati düzəliş uğurla saxlanıldı və audit jurnalına qeyd edildi.";
        }

        return RedirectToAction(nameof(Details), new { id = vm.CohortId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        var (ok, error) = await _apiClient.DeleteCohortAsync(id);
        if (!ok)
        {
            TempData["Error"] = error;
        }
        else
        {
            TempData["Success"] = "Kohort uğurla silindi.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(Guid id)
    {
        var cohort = await _apiClient.GetCohortByIdAsync(id);
        if (cohort == null)
        {
            if (TempData != null) TempData["Error"] = "Kohort tapılmadı.";
            return RedirectToAction(nameof(Index));
        }

        var teachers = await _apiClient.GetUsersAsync(role: UserRoles.Teacher, pageSize: 100);
        ViewBag.Teachers = teachers?.Items ?? [];

        var vm = new EditCohortViewModel
        {
            Id = cohort.Id,
            Name = cohort.Name,
            TeacherId = cohort.TeacherId,
            StartDate = cohort.StartDate,
            EndDate = cohort.EndDate,
            TotalHours = cohort.TotalHours,
            QuizWeight = cohort.QuizWeight,
            MiniProjectWeight = cohort.MiniProjectWeight,
            FinalWeight = cohort.FinalWeight,
            MaxAbsenceLimit = cohort.MaxAbsenceLimit,
            LateToAbsenceRatio = cohort.LateToAbsenceRatio,
            Status = cohort.Status
        };

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(EditCohortViewModel vm)
    {
        if (vm.QuizWeight + vm.MiniProjectWeight + vm.FinalWeight != 100m)
        {
            ModelState.AddModelError("", "Akademik çəkilərin cəmi mütləq 100% olmalıdır (Quiz + Mini Layihə + Final = 100).");
        }

        if (vm.EndDate.HasValue && vm.EndDate.Value <= vm.StartDate)
        {
            ModelState.AddModelError("EndDate", "Bitmə tarixi başlama tarixindən sonra olmalıdır.");
        }

        if (!ModelState.IsValid)
        {
            var teachers = await _apiClient.GetUsersAsync(role: UserRoles.Teacher, pageSize: 100);
            ViewBag.Teachers = teachers?.Items ?? [];
            return View(vm);
        }

        var dto = new UpdateCohortDto(
            Name: vm.Name.Trim(),
            TeacherId: vm.TeacherId,
            StartDate: vm.StartDate,
            EndDate: vm.EndDate,
            TotalHours: vm.TotalHours,
            QuizWeight: vm.QuizWeight,
            MiniProjectWeight: vm.MiniProjectWeight,
            FinalWeight: vm.FinalWeight,
            MaxAbsenceLimit: vm.MaxAbsenceLimit,
            LateToAbsenceRatio: vm.LateToAbsenceRatio,
            Status: vm.Status
        );

        var (ok, error) = await _apiClient.UpdateCohortAsync(vm.Id, dto);
        if (!ok)
        {
            if (TempData != null) TempData["Error"] = error ?? "Kohort yenilənərkən xəta baş verdi.";
            var teachers = await _apiClient.GetUsersAsync(role: UserRoles.Teacher, pageSize: 100);
            ViewBag.Teachers = teachers?.Items ?? [];
            return View(vm);
        }

        if (TempData != null) TempData["Success"] = "Kohort parametrləri uğurla yeniləndi.";
        return RedirectToAction(nameof(Details), new { id = vm.Id });
    }

    [HttpGet]
    public async Task<IActionResult> Certificates(Guid id, bool check = false)
    {
        var cohort = await _apiClient.GetCohortByIdAsync(id);
        if (cohort == null)
        {
            if (TempData != null) TempData["Error"] = "Kohort tapılmadı.";
            return RedirectToAction(nameof(Index));
        }

        var vm = new CohortCertificatesViewModel { Cohort = cohort };
        if (check)
        {
            var (students, error) = await _apiClient.GetCohortEligibilityAsync(id);
            vm.Eligibility = students;
            vm.EligibilityError = error;
        }

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> IssueCertificates(Guid id)
    {
        var (issued, error) = await _apiClient.IssueCohortCertificatesAsync(id);
        if (TempData != null)
        {
            if (issued.HasValue) TempData["Success"] = $"Yeni verilən sertifikat sayı: {issued.Value}.";
            else TempData["Error"] = error ?? "Sertifikatlar verilə bilmədi.";
        }

        return RedirectToAction(nameof(Certificates), new { id, check = true });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> FinalizeCohort(Guid id)
    {
        var (ok, error) = await _apiClient.FinalizeCohortAsync(id);
        if (TempData != null)
        {
            if (ok) TempData["Success"] = "Kohort bitirildi, ballar rəsmiləşdi, uyğun tələbələrə sertifikat verildi.";
            else TempData["Error"] = error ?? "Kohort bitirilə bilmədi.";
        }

        return RedirectToAction(nameof(Certificates), new { id, check = true });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReinstateStudent(ReinstateStudentViewModel vm)
    {
        if (string.IsNullOrWhiteSpace(vm.Reason))
        {
            if (TempData != null) TempData["Error"] = "Bərpa üçün məcburi səbəb daxil edilməlidir.";
            return RedirectToAction(nameof(Details), new { id = vm.CohortId });
        }

        var (ok, error) = await _apiClient.ReinstateStudentInCohortAsync(vm.CohortId, vm.StudentId, vm.Reason);
        if (!ok)
        {
            if (TempData != null) TempData["Error"] = error ?? "Tələbəni bərpa etmək mümkün olmadı.";
        }
        else
        {
            if (TempData != null) TempData["Success"] = "Tələbə uğurla bərpa edildi və audit qeydi yaradıldı.";
        }

        return RedirectToAction(nameof(Details), new { id = vm.CohortId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AdjustAttendance(AdjustAttendanceViewModel vm)
    {
        var (ok, error) = await _apiClient.AdjustAttendanceAsync(vm.CohortId, vm.StudentId, vm.Date, vm.Status);
        if (!ok)
        {
            if (TempData != null) TempData["Error"] = error ?? "Davamiyyət düzəlişi icra edilə bilmədi.";
        }
        else
        {
            if (TempData != null) TempData["Success"] = "Davamiyyət düzəlişi uğurla qeydə alındı.";
        }

        return RedirectToAction(nameof(Details), new { id = vm.CohortId });
    }
}
