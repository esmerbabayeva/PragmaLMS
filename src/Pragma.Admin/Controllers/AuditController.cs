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
    public async Task<IActionResult> Index(
        string? actionFilter = null,
        DateTime? fromDate = null,
        DateTime? toDate = null,
        string? user = null,
        int pageNumber = 1)
    {
        var effectiveAction = !string.IsNullOrWhiteSpace(actionFilter)
            ? actionFilter
            : (Request?.Query.TryGetValue("action", out var qAction) == true ? qAction.ToString() : null);

        if (fromDate.HasValue && toDate.HasValue && fromDate.Value.Date > toDate.Value.Date)
        {
            return View(new AuditLogListViewModel
            {
                Logs = new([], 0, 1, 25),
                Action = effectiveAction,
                FromDate = fromDate,
                ToDate = toDate,
                User = user,
                DateRangeError = "Başlanğıc tarix bitiş tarixindən böyük ola bilməz."
            });
        }

        var fromUtc = fromDate.HasValue ? BakuTime.StartOfBakuDayUtc(fromDate.Value) : (DateTime?)null;
        var toUtc = toDate.HasValue ? BakuTime.StartOfBakuDayUtc(toDate.Value.AddDays(1)).AddTicks(-1) : (DateTime?)null;

        var logs = await _apiClient.GetAuditLogsAsync(pageNumber, 25, effectiveAction, fromUtc, toUtc, user);

        var vm = new AuditLogListViewModel
        {
            Logs = logs ?? new([], 0, 1, 25),
            Action = effectiveAction,
            FromDate = fromDate,
            ToDate = toDate,
            User = user
        };

        return View(vm);
    }
}
