using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pragma.Admin.Models;
using Pragma.Admin.Services;
using Pragma.Domain.Enums;

namespace Pragma.Admin.Controllers;

[Authorize(Roles = UserRoles.Admin)]
public class AuditController : Controller
{
    private readonly IPragmaApiClient _apiClient;

    public AuditController(IPragmaApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? action, int pageNumber = 1)
    {
        var logs = await _apiClient.GetAuditLogsAsync(pageNumber, 25, action);

        var vm = new AuditLogListViewModel
        {
            Logs = logs ?? new([], 0, 1, 25),
            Action = action
        };

        return View(vm);
    }
}
