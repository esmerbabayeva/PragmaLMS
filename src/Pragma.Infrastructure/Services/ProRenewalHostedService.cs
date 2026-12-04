using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Pragma.Application.Contracts;

namespace Pragma.Infrastructure.Services;

/// <summary>
/// Gündə bir dəfə (və ya konfiqurasiya edilən intervalla) müddəti bitmiş Pro abunəliklərini yoxlayıb yeniləyir.
/// </summary>
public sealed class ProRenewalHostedService : BackgroundService
{
    private const int DefaultIntervalMinutes = 1440;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<ProRenewalHostedService> _logger;

    public ProRenewalHostedService(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<ProRenewalHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = GetCheckInterval();
        _logger.LogInformation("ProRenewalHostedService started with check interval {IntervalMinutes} minute(s).", interval.TotalMinutes);

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
            await RunCycleAsync(stoppingToken);

            using var timer = new PeriodicTimer(interval);
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await RunCycleAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown
        }
    }

    private async Task RunCycleAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var renewalService = scope.ServiceProvider.GetRequiredService<IProRenewalService>();
            var summary = await renewalService.ProcessDueRenewalsAsync(ct);
            if (summary.ProcessedCount > 0)
            {
                _logger.LogInformation(
                    "Pro renewal cycle completed: processed={Processed}, renewed={Renewed}, failed={Failed}",
                    summary.ProcessedCount, summary.RenewedCount, summary.FailedCount);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled error while running scheduled Pro subscription renewal check.");
        }
    }

    private TimeSpan GetCheckInterval()
    {
        var minutes = int.TryParse(_configuration["Subscription:RenewalCheckIntervalMinutes"], out var configured) && configured > 0
            ? configured
            : DefaultIntervalMinutes;
        return TimeSpan.FromMinutes(minutes);
    }
}
