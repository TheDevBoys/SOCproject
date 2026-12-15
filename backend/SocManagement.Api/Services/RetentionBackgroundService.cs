using Microsoft.Extensions.Options;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;

namespace SocManagement.Api.Services;

public class RetentionBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptionsMonitor<RetentionOptions> _options;
    private readonly ILogger<RetentionBackgroundService> _logger;

    public RetentionBackgroundService(IServiceScopeFactory scopeFactory, IOptionsMonitor<RetentionOptions> options,
        ILogger<RetentionBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.CurrentValue.AutomaticCleanupEnabled)
        {
            _logger.LogInformation("Automatic retention cleanup is disabled. Set Retention:AutomaticCleanupEnabled to true after the retention rules have been reviewed.");
        }

        try
        {
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                var options = _options.CurrentValue;

                if (options.AutomaticCleanupEnabled)
                {
                    try
                    {
                        await RunOnceAsync(stoppingToken);
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError("Unexpected retention cleanup failure: {ExceptionType}.", ex.GetType().Name);
                    }
                }

                await Task.Delay(TimeSpan.FromMinutes(options.NormalizedIntervalMinutes), stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var retention = scope.ServiceProvider.GetRequiredService<IRetentionService>();

        try
        {
            var result = await retention.RunAsync(stoppingToken);

            if (!result.LockAcquired)
            {
                _logger.LogInformation("Retention cleanup skipped: another instance is running it.");
                return;
            }

            _logger.LogInformation(
                "Retention cleanup finished: {Cases} cases, {Alerts} false-positive alerts, {Linked} case alerts, {Evidence} evidence files deleted.",
                result.Cases, result.FalsePositiveAlerts, result.LinkedAlerts, result.EvidenceFiles);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Retention cleanup failed; the current batch was rolled back and will be retried in the next run.");

            try
            {
                var audit = scope.ServiceProvider.GetRequiredService<IAuditService>();
                await audit.WriteAsync(new AuditEvent(AuditCategory.Retention, AuditActions.RetentionCleanupFailed)
                {
                    Actor = AuditActor.System,
                    TargetType = AuditTargets.Retention,
                    TargetName = "Automatic retention cleanup",
                    Success = false,
                    Details = ex.GetType().Name
                }, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception auditException)
            {
                _logger.LogError("Could not record retention cleanup failure: {ExceptionType}.", auditException.GetType().Name);
            }
        }
    }
}
