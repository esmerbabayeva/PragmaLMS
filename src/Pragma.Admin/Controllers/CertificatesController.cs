using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pragma.Admin.Models;
using Pragma.Admin.Services;
using Pragma.Domain.Enums;

namespace Pragma.Admin.Controllers;

[Authorize(Roles = UserRoles.Admin)]
public class CertificatesController : Controller
{
    private readonly IPragmaApiClient _apiClient;

    public CertificatesController(IPragmaApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? search, bool? isRevoked, int pageNumber = 1)
    {
        var certificates = await _apiClient.GetCertificatesAsync(search, isRevoked, pageNumber, 20);

        var vm = new CertificateListViewModel
        {
            Certificates = certificates ?? new([], 0, 1, 20),
            Search = search,
            IsRevoked = isRevoked
        };

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Revoke(RevokeCertificateViewModel vm)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Sertifikatı ləğv etmək üçün səbəb daxil edilməlidir.";
            return RedirectToAction(nameof(Index));
        }

        var ok = await _apiClient.RevokeCertificateAsync(vm.CertificateCode, vm.Reason);
        if (!ok)
        {
            TempData["Error"] = "Sertifikat ləğv edilərkən xəta baş verdi.";
        }
        else
        {
            TempData["Success"] = $"Sertifikat ({vm.CertificateCode}) uğurla ləğv edildi və status ictimai yoxlama səhifəsində yeniləndi.";
        }

        return RedirectToAction(nameof(Index));
    }
}
