using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pragma.Admin.Models;
using Pragma.Admin.Services;
using Pragma.Application.DTOs.Categories;
using Pragma.Domain.Enums;

namespace Pragma.Admin.Controllers;

[Authorize(Roles = UserRoles.Admin)]
public class CategoriesController : Controller
{
    private readonly IPragmaApiClient _apiClient;

    public CategoriesController(IPragmaApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var categories = await _apiClient.GetCategoriesAsync() ?? [];
        var vm = new CategoryListViewModel
        {
            Categories = categories,
            NewCategory = new CreateCategoryViewModel()
        };

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        [Bind(Prefix = "NewCategory")] CreateCategoryViewModel? newCategory,
        CreateCategoryViewModel? directModel)
    {
        var hasNewCategoryPrefix = Request?.HasFormContentType == true &&
            Request.Form.Keys.Any(k => k.StartsWith("NewCategory.", StringComparison.OrdinalIgnoreCase));
        var model = hasNewCategoryPrefix ? (newCategory ?? new CreateCategoryViewModel()) : (directModel ?? newCategory ?? new CreateCategoryViewModel());

        ModelState.Clear();
        if (!TryValidateModel(model))
        {
            var categories = await _apiClient.GetCategoriesAsync() ?? [];
            return View("Index", new CategoryListViewModel { Categories = categories, NewCategory = model });
        }

        var translations = new List<CategoryTranslationDto>
        {
            new("az", model.Name.Trim(), model.Description?.Trim())
        };
        if (!string.IsNullOrWhiteSpace(model.NameEn))
            translations.Add(new("en", model.NameEn.Trim(), model.DescriptionEn?.Trim()));
        if (!string.IsNullOrWhiteSpace(model.NameRu))
            translations.Add(new("ru", model.NameRu.Trim(), model.DescriptionRu?.Trim()));

        var dto = new CreateCategoryDto(
            Name: model.Name.Trim(),
            Description: model.Description?.Trim(),
            IconName: model.IconName?.Trim(),
            SortOrder: model.SortOrder,
            Translations: translations
        );

        var (success, errorMessage) = await _apiClient.CreateCategoryAsync(dto);
        if (success)
            TempData["Success"] = $"'{model.Name}' kateqoriyası uğurla yaradıldı!";
        else
            TempData["Error"] = errorMessage ?? "Kateqoriya yaradılarkən xəta baş verdi.";

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(EditCategoryViewModel model)
    {
        if (!ModelState.IsValid)
        {
            if (TempData != null) TempData["Error"] = "Kateqoriya məlumatları natamamdır.";
            return RedirectToAction(nameof(Index));
        }

        var translations = new List<CategoryTranslationDto>
        {
            new("az", model.Name.Trim(), model.Description?.Trim())
        };
        if (!string.IsNullOrWhiteSpace(model.NameEn))
            translations.Add(new("en", model.NameEn.Trim(), model.DescriptionEn?.Trim()));
        if (!string.IsNullOrWhiteSpace(model.NameRu))
            translations.Add(new("ru", model.NameRu.Trim(), model.DescriptionRu?.Trim()));

        var dto = new CreateCategoryDto(
            Name: model.Name.Trim(),
            Description: model.Description?.Trim(),
            IconName: model.IconName?.Trim(),
            SortOrder: model.SortOrder,
            Translations: translations
        );

        var (success, errorMessage) = await _apiClient.UpdateCategoryAsync(model.Id, dto);
        if (success)
        {
            if (TempData != null) TempData["Success"] = $"'{model.Name}' kateqoriyası uğurla yeniləndi!";
        }
        else
        {
            if (TempData != null) TempData["Error"] = errorMessage ?? "Kateqoriya yenilənərkən xəta baş verdi.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        var (success, errorMessage) = await _apiClient.DeleteCategoryAsync(id);
        if (success)
        {
            if (TempData != null) TempData["Success"] = "Kateqoriya uğurla silindi.";
        }
        else
        {
            if (TempData != null) TempData["Error"] = errorMessage ?? "Bu kateqoriyaya bağlı aktiv kurslar mövcuddur. Silinə bilməz.";
        }

        return RedirectToAction(nameof(Index));
    }
}
